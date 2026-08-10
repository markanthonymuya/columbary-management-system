using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Infrastructure;

public sealed class LocalUserAccountService(string databasePath, string? googleOAuthClientPath = null) : IUserAccountService
{
    private const int Iterations = 150_000;
    private const string BootstrapPassword = "Admin@12345";

    public async Task EnsureReadyAsync(CancellationToken cancellationToken = default)
    {
        await new DatabaseInitializer(databasePath).InitializeAsync(cancellationToken);
        using var db = NativeSqliteDatabase.Open(databasePath);
        AddColumn(db,"username","TEXT COLLATE NOCASE"); AddColumn(db,"password_hash","TEXT");
        AddColumn(db,"password_salt","TEXT"); AddColumn(db,"must_change_password","INTEGER NOT NULL DEFAULT 0");
        AddColumn(db,"last_login_utc","TEXT");
        AddColumn(db,"can_edit_transactions","INTEGER NOT NULL DEFAULT 1");
        _=SecureApplicationClock.Now(db);
        db.Execute("CREATE UNIQUE INDEX IF NOT EXISTS ux_users_username ON users(username) WHERE username IS NOT NULL");
        var existing=db.Query("SELECT id FROM users WHERE role=2 ORDER BY created_utc LIMIT 1").FirstOrDefault();
        if(existing is null)
        {
            var id=Guid.Parse("11111111-1111-1111-1111-111111111111"); var credentials=Hash(BootstrapPassword);
            db.Execute("INSERT INTO users(id,google_subject,email,display_name,role,is_active,created_utc,username,password_hash,password_salt,must_change_password) VALUES(?1,?2,?3,?4,2,1,?5,'admin',?6,?7,1)",
                id.ToString(),$"local:{id}","admin@local","System Administrator",DateTimeOffset.UtcNow.ToString("O"),credentials.Hash,credentials.Salt);
        }
        else if(db.QueryText("SELECT username FROM users WHERE id=?1",existing["id"]!) is null)
        {
            var credentials=Hash(BootstrapPassword);
            db.Execute("UPDATE users SET username='admin',password_hash=?1,password_salt=?2,must_change_password=1 WHERE id=?3",credentials.Hash,credentials.Salt,existing["id"]!);
        }
    }

    public Task<LocalSignInResult?> SignInAsync(string username,string password,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested(); using var db=NativeSqliteDatabase.Open(databasePath);
        var row=db.Query("SELECT id,google_subject,email,display_name,role,is_active,can_edit_transactions,password_hash,password_salt,must_change_password FROM users WHERE username=?1 COLLATE NOCASE",username.Trim()).SingleOrDefault();
        if(row is null||row["is_active"]!="1"||string.IsNullOrWhiteSpace(row["password_hash"])||!Verify(password,row["password_salt"]!,row["password_hash"]!))return Task.FromResult<LocalSignInResult?>(null);
        var now=SecureApplicationClock.Now(db).ToString("O");db.Execute("UPDATE users SET last_login_utc=?1 WHERE id=?2",now,row["id"]!);
        var user=new AuthenticatedUser(Guid.Parse(row["id"]!),row["google_subject"]!,row["email"]!,row["display_name"]!,(UserRole)int.Parse(row["role"]!),row["can_edit_transactions"]=="1");
        return Task.FromResult<LocalSignInResult?>(new(user,row["must_change_password"]=="1"));
    }

    public async Task<LocalSignInResult> SignInWithGoogleAsync(CancellationToken cancellationToken=default)
    {
        if(string.IsNullOrWhiteSpace(googleOAuthClientPath))throw new InvalidOperationException("Google sign-in is not configured on this installation.");
        var identity=await GoogleOAuthIdentity.SignInAsync(googleOAuthClientPath,cancellationToken);
        using var db=NativeSqliteDatabase.Open(databasePath);
        var row=db.Query("SELECT id,google_subject,email,display_name,role,is_active,can_edit_transactions FROM users WHERE google_subject=?1 OR (email=?2 COLLATE NOCASE AND username IS NOT NULL) ORDER BY CASE WHEN google_subject=?1 THEN 0 ELSE 1 END LIMIT 1",identity.Subject,identity.Email).SingleOrDefault();
        if(row is null)throw new UnauthorizedAccessException($"The verified Google email {identity.Email} is not registered in User Accounts. Ask an administrator to add or update this email first.");
        if(row["is_active"]!="1")throw new UnauthorizedAccessException("This system user account is inactive.");
        var user=new AuthenticatedUser(Guid.Parse(row["id"]!),identity.Subject,identity.Email,row["display_name"]!,(UserRole)int.Parse(row["role"]!),row["can_edit_transactions"]=="1");
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            if(!string.Equals(row["google_subject"],identity.Subject,StringComparison.Ordinal))
            {
                db.Execute("UPDATE users SET google_subject=?1,email=?2,last_login_utc=?3 WHERE id=?4",identity.Subject,identity.Email,DateTimeOffset.UtcNow.ToString("O"),row["id"]!);
                Audit(db,user,"LinkGoogleIdentity",user.UserId,$"Linked verified Google account {identity.Email}","Update");
            }
            else db.Execute("UPDATE users SET email=?1,last_login_utc=?2 WHERE id=?3",identity.Email,DateTimeOffset.UtcNow.ToString("O"),row["id"]!);
            db.Execute("COMMIT");
        }
        catch{db.Execute("ROLLBACK");throw;}
        return new LocalSignInResult(user,false);
    }

    public Task<IReadOnlyList<UserAccountItem>> GetUsersAsync(AuthenticatedUser actor,CancellationToken cancellationToken=default)
    {
        RequireAdmin(actor);using var db=NativeSqliteDatabase.Open(databasePath);
        var items=db.Query("SELECT id,username,display_name,email,role,is_active,can_edit_transactions,must_change_password,last_login_utc FROM users WHERE username IS NOT NULL ORDER BY display_name")
            .Select(x=>new UserAccountItem(Guid.Parse(x["id"]!),x["username"]!,x["display_name"]!,x["email"]!,(UserRole)int.Parse(x["role"]!),x["is_active"]=="1",x["can_edit_transactions"]=="1",x["must_change_password"]=="1",DateTimeOffset.TryParse(x["last_login_utc"],out var date)?date:null)).ToList();
        return Task.FromResult<IReadOnlyList<UserAccountItem>>(items);
    }

    public Task CreateUserAsync(string username,string displayName,string? email,UserRole role,bool canEditTransactions,string temporaryPassword,AuthenticatedUser actor,CancellationToken cancellationToken=default)
    {
        RequireAdmin(actor);Validate(username,displayName,temporaryPassword);using var db=NativeSqliteDatabase.Open(databasePath);var id=Guid.NewGuid();var credentials=Hash(temporaryPassword);var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");
        try{db.Execute("INSERT INTO users(id,google_subject,email,display_name,role,is_active,can_edit_transactions,created_utc,created_by_user_id,username,password_hash,password_salt,must_change_password) VALUES(?1,?2,?3,?4,?5,1,?6,?7,?8,?9,?10,?11,1)",id.ToString(),$"local:{id}",Email(email,username),displayName.Trim(),(int)role,canEditTransactions?1:0,now,actor.UserId.ToString(),username.Trim(),credentials.Hash,credentials.Salt);Audit(db,actor,"CreateUser",id,$"Created {role} account {username.Trim()}","Insert");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task UpdateUserAsync(Guid userId,string displayName,string? email,UserRole role,bool isActive,bool canEditTransactions,AuthenticatedUser actor,CancellationToken cancellationToken=default)
    {
        RequireAdmin(actor);if(string.IsNullOrWhiteSpace(displayName))throw new InvalidOperationException("Display name is required.");using var db=NativeSqliteDatabase.Open(databasePath);var target=db.Query("SELECT username,role,is_active FROM users WHERE id=?1",userId.ToString()).SingleOrDefault()??throw new InvalidOperationException("User was not found.");
        if(target["role"]=="2"&&target["is_active"]=="1"&&(role!=UserRole.Administrator||!isActive)&&db.QueryInt64("SELECT COUNT(*) FROM users WHERE role=2 AND is_active=1")<=1)throw new InvalidOperationException("The final active administrator cannot be deactivated or changed to Secretary.");
        db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE users SET display_name=?1,email=?2,role=?3,is_active=?4,can_edit_transactions=?5 WHERE id=?6",displayName.Trim(),Email(email,target["username"]!),(int)role,isActive?1:0,canEditTransactions?1:0,userId.ToString());Audit(db,actor,"UpdateUser",userId,$"Updated account {target["username"]}; transaction editing {(canEditTransactions?"enabled":"disabled")}","Update");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task ResetPasswordAsync(Guid userId,string temporaryPassword,AuthenticatedUser actor,CancellationToken cancellationToken=default)
    {RequireAdmin(actor);ValidatePassword(temporaryPassword);using var db=NativeSqliteDatabase.Open(databasePath);var credentials=Hash(temporaryPassword);db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE users SET password_hash=?1,password_salt=?2,must_change_password=1 WHERE id=?3",credentials.Hash,credentials.Salt,userId.ToString());Audit(db,actor,"ResetUserPassword",userId,"Reset temporary password; change required at next sign-in","Update");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;}

    public Task ChangeOwnPasswordAsync(Guid userId,string newPassword,CancellationToken cancellationToken=default)
    {ValidatePassword(newPassword);using var db=NativeSqliteDatabase.Open(databasePath);var credentials=Hash(newPassword);db.Execute("UPDATE users SET password_hash=?1,password_salt=?2,must_change_password=0 WHERE id=?3",credentials.Hash,credentials.Salt,userId.ToString());return Task.CompletedTask;}

    private static void AddColumn(NativeSqliteDatabase db,string name,string declaration){if(db.QueryInt64($"SELECT COUNT(*) FROM pragma_table_info('users') WHERE name='{name}'")==0)db.Execute($"ALTER TABLE users ADD COLUMN {name} {declaration}");}
    private static void RequireAdmin(AuthenticatedUser actor){if(actor.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may manage users.");}
    private static void Validate(string username,string displayName,string password){if(string.IsNullOrWhiteSpace(username)||username.Trim().Length<3)throw new InvalidOperationException("Username must contain at least 3 characters.");if(username.Any(char.IsWhiteSpace))throw new InvalidOperationException("Username cannot contain spaces.");if(string.IsNullOrWhiteSpace(displayName))throw new InvalidOperationException("Display name is required.");ValidatePassword(password);}
    private static void ValidatePassword(string value){if(value.Length<10||!value.Any(char.IsUpper)||!value.Any(char.IsLower)||!value.Any(char.IsDigit))throw new InvalidOperationException("Password must contain at least 10 characters, including uppercase, lowercase, and a number.");}
    private static string Email(string? email,string username)=>string.IsNullOrWhiteSpace(email)?$"{username.Trim()}@local":email.Trim();
    private static (string Hash,string Salt) Hash(string password){var salt=RandomNumberGenerator.GetBytes(16);var hash=Rfc2898DeriveBytes.Pbkdf2(password,salt,Iterations,HashAlgorithmName.SHA256,32);return(Convert.ToBase64String(hash),Convert.ToBase64String(salt));}
    private static bool Verify(string password,string salt,string expected){var actual=Rfc2898DeriveBytes.Pbkdf2(password,Convert.FromBase64String(salt),Iterations,HashAlgorithmName.SHA256,32);return CryptographicOperations.FixedTimeEquals(actual,Convert.FromBase64String(expected));}
    private static void Audit(NativeSqliteDatabase db,AuthenticatedUser actor,string action,Guid entityId,string reason,string operation)
    {var installation=db.Query("SELECT id,organization_id,database_lineage_id,last_change_sequence FROM installations WHERE state=1 ORDER BY created_utc LIMIT 1").SingleOrDefault();if(installation is null)return;var sequence=long.Parse(installation["last_change_sequence"]!)+1;var changeId=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");var payload=JsonSerializer.Serialize(new{action,entityId,reason});var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));db.Execute("UPDATE installations SET last_change_sequence=?1 WHERE id=?2",sequence,installation["id"]!);db.Execute("INSERT INTO change_log(change_id,organization_id,database_lineage_id,origin_installation_id,sequence_number,entity_type,entity_id,operation,payload_json,payload_sha256,occurred_utc) VALUES(?1,?2,?3,?4,?5,'User',?6,?7,?8,?9,?10)",changeId.ToString(),installation["organization_id"]!,installation["database_lineage_id"]!,installation["id"]!,sequence,entityId.ToString(),operation,payload,hash,now);db.Execute("INSERT INTO audit_events(id,user_id,installation_id,action,entity_type,entity_id,reason,occurred_utc,change_id) VALUES(?1,?2,?3,?4,'User',?5,?6,?7,?8)",Guid.NewGuid().ToString(),actor.UserId.ToString(),installation["id"]!,action,entityId.ToString(),reason,now,changeId.ToString());}
}
