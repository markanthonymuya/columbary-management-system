using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Columbary.Application;

namespace Columbary.Infrastructure;

public sealed class BackupService(string databasePath,string templatePath):IBackupService
{
    public Task<BackupReceipt> CreateVerifiedBackupAsync(string destinationDirectory,Guid userId,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();Directory.CreateDirectory(destinationDirectory);
        using(var db=NativeSqliteDatabase.Open(databasePath))db.Execute("PRAGMA wal_checkpoint(FULL)");
        var created=DateTimeOffset.Now;var fileName=$"Columbary_{created:yyyyMMdd_HHmmss}.cmbak";var output=Path.Combine(destinationDirectory,fileName);var temporary=Path.Combine(Path.GetTempPath(),$"columbary-backup-{Guid.NewGuid():N}");Directory.CreateDirectory(temporary);
        try
        {
            var snapshot=Path.Combine(temporary,"columbary.db");File.Copy(databasePath,snapshot,true);
            var templates=Path.Combine(temporary,"print-templates.json");if(File.Exists(templatePath))File.Copy(templatePath,templates,true);
            long sequence;string installation;using(var db=NativeSqliteDatabase.Open(databasePath)){sequence=db.QueryInt64("SELECT COALESCE(MAX(last_change_sequence),0) FROM installations");installation=db.QueryText("SELECT id FROM installations WHERE state=1 ORDER BY created_utc LIMIT 1")??"unknown";}
            var manifest=new BackupManifest("Columbary Management System",1,created,Environment.MachineName,installation,sequence,Sha(snapshot),File.Exists(templates)?Sha(templates):null);
            File.WriteAllText(Path.Combine(temporary,"manifest.json"),JsonSerializer.Serialize(manifest,new JsonSerializerOptions{WriteIndented=true}));
            ZipFile.CreateFromDirectory(temporary,output,CompressionLevel.Optimal,false);
            using(var archive=ZipFile.OpenRead(output)){var dbEntry=archive.GetEntry("columbary.db")??throw new InvalidDataException("Backup snapshot is missing.");using var stream=dbEntry.Open();if(Sha(stream)!=manifest.DatabaseSha256)throw new InvalidDataException("Backup verification failed.");}
            var packageSha=Sha(output);using(var db=NativeSqliteDatabase.Open(databasePath)){var installationId=db.QueryText("SELECT id FROM installations WHERE state=1 ORDER BY created_utc LIMIT 1")??throw new InvalidOperationException("Active installation was not found.");db.Execute("INSERT INTO backup_history(id,installation_id,file_name,destination_category,base_version,change_sequence,sha256,result,created_utc,created_by_user_id) VALUES(?1,?2,?3,'User selected','1',?4,?5,1,?6,?7)",Guid.NewGuid().ToString(),installationId,fileName,sequence,packageSha,created.ToUniversalTime().ToString("O"),userId.ToString());}
            return Task.FromResult(new BackupReceipt(output,packageSha,created,sequence));
        }
        finally{if(Directory.Exists(temporary))Directory.Delete(temporary,true);}
    }

    public Task<RestoreReceipt> RestoreVerifiedBackupAsync(string backupFile,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if(!File.Exists(backupFile))throw new FileNotFoundException("The selected backup file was not found.",backupFile);
        var dataDirectory=Path.GetDirectoryName(databasePath)??throw new InvalidOperationException("The database folder was not found.");
        Directory.CreateDirectory(dataDirectory);
        var temporary=Path.Combine(dataDirectory,$"restore-{Guid.NewGuid():N}.db");
        try
        {
            using var archive=ZipFile.OpenRead(backupFile);
            var manifestEntry=archive.GetEntry("manifest.json")??throw new InvalidDataException("This is not a valid Columbary backup: manifest.json is missing.");
            BackupManifest manifest;
            using(var stream=manifestEntry.Open())manifest=JsonSerializer.Deserialize<BackupManifest>(stream)??throw new InvalidDataException("The backup manifest is invalid.");
            if(manifest.Product!="Columbary Management System"||manifest.FormatVersion!=1)throw new InvalidDataException("This backup format is not supported by this version of the app.");
            var databaseEntry=archive.GetEntry("columbary.db")??throw new InvalidDataException("The backup database is missing.");
            using(var source=databaseEntry.Open())using(var destination=File.Create(temporary))source.CopyTo(destination);
            if(!string.Equals(Sha(temporary),manifest.DatabaseSha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("The selected backup failed its database checksum. It was not restored.");
            using(var restored=NativeSqliteDatabase.Open(temporary))
            {
                if(restored.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='installations'")!=1)throw new InvalidDataException("The selected file does not contain a valid Columbary database.");
            }
            var timestamp=DateTimeOffset.Now.ToString("yyyyMMdd_HHmmss");
            var safetyCopy=Path.Combine(dataDirectory,$"columbary_before_restore_{timestamp}.db");
            if(File.Exists(databasePath))File.Replace(temporary,databasePath,safetyCopy,true);else File.Move(temporary,databasePath);
            var templateEntry=archive.GetEntry("print-templates.json");
            if(templateEntry is not null&&manifest.TemplatesSha256 is not null)
            {
                var templateTemporary=Path.Combine(dataDirectory,$"restore-templates-{Guid.NewGuid():N}.json");
                using(var source=templateEntry.Open())using(var destination=File.Create(templateTemporary))source.CopyTo(destination);
                if(!string.Equals(Sha(templateTemporary),manifest.TemplatesSha256,StringComparison.OrdinalIgnoreCase)){File.Delete(templateTemporary);throw new InvalidDataException("The database was restored, but the print-template checksum failed. The prior templates were retained.");}
                File.Copy(templateTemporary,templatePath,true);File.Delete(templateTemporary);
            }
            return Task.FromResult(new RestoreReceipt(manifest.CreatedAt,manifest.ComputerName,manifest.ChangeSequence,safetyCopy));
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    private static string Sha(string path){using var stream=File.OpenRead(path);return Sha(stream);}
    private static string Sha(Stream stream)=>Convert.ToHexString(SHA256.HashData(stream));
    private sealed record BackupManifest(string Product,int FormatVersion,DateTimeOffset CreatedAt,string ComputerName,string InstallationId,long ChangeSequence,string DatabaseSha256,string? TemplatesSha256);
}
