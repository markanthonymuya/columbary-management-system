namespace Columbary.Domain;

public static class NicheCode
{
    public static bool IsValid(string? value)
    {
        if (!TryParse(value,out var block,out var column,out var row)) return false;
        return column is >=1 and <=50 && row is >=1 and <=7
            && string.Equals(value!.Trim(),Format(block,column,row),StringComparison.Ordinal);
    }

    public static bool TryParse(string? value,out string block,out int column,out int row)
    {
        block=string.Empty;column=0;row=0;
        if(string.IsNullOrWhiteSpace(value))return false;
        value=value.Trim().ToUpperInvariant();var separator=value.IndexOf('-');
        if(separator<2||separator==value.Length-1)return false;
        var prefix=value[..separator];var digitAt=prefix.IndexOfAny("0123456789".ToCharArray());
        if(digitAt is <1 or >3)return false;
        block=prefix[..digitAt];
        return block.All(c=>c is >= 'A' and <= 'Z')
            &&int.TryParse(prefix.AsSpan(digitAt),out column)
            &&int.TryParse(value.AsSpan(separator+1),out row)&&row is >=1 and <=7;
    }

    public static string Format(char block,int column,int row)=>$"{block}{column:00}-{row}";
    public static string Format(string block,int column,int row)=>$"{block.Trim().ToUpperInvariant()}{column:00}-{row}";

    public static string Describe(string value)
    {
        if(!IsValid(value))return value;
        TryParse(value,out _,out var column,out var row);
        var names=new[]{"Lower A","Lower B","Middle A","Middle B","Middle C","Upper A","Upper B"};
        return $"{value} ({names[row-1]}-{column})";
    }

    public static string DescribeLocation(string value,bool includeBlockName=false)
    {
        if(!IsValid(value))return value;
        TryParse(value,out var block,out var column,out var row);
        var rows=new[]{"Lower A","Lower B","Middle A","Middle B","Middle C","Upper A","Upper B"};
        var blocks=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"]="Sister Lucia",["B"]="Saint Francisco",["C"]="Saint Jacinta",["D"]="Angel of Peace",
            ["E"]="Sacred Heart of Jesus",["F"]="Immaculate Heart of Mary",["G"]="Saint Joseph",
            ["H"]="Saint Vincent De Paul",["P"]="Padre Pio",["Q"]="Extra Block"
        };
        var location=$"{rows[row-1]}-{column} ({value})";
        return includeBlockName&&blocks.TryGetValue(block,out var blockName)?$"{blockName} {location}":location;
    }
}

public static class DocumentNumber
{
    public static string Format(long sequence) =>
        sequence < 1 ? throw new ArgumentOutOfRangeException(nameof(sequence)) :
        sequence <= 99_999 ? sequence.ToString("D5") : sequence.ToString();

    public static bool IsValidPhysicalReceipt(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim().ToUpperInvariant();
        foreach (var prefix in new[] { "AR#", "DEP#", "CV#", "JV#", "INV#" })
            if (text.StartsWith(prefix, StringComparison.Ordinal)) { text = text[prefix.Length..]; break; }
        return text.Length == 5 && text.All(char.IsDigit);
    }

    public static long ParseSequence(string value)
    {
        var text = value.Trim().ToUpperInvariant();
        foreach (var prefix in new[] { "AR#", "DEP#", "CV#", "JV#", "INV#" })
            if (text.StartsWith(prefix, StringComparison.Ordinal)) { text = text[prefix.Length..]; break; }
        return long.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string Prefix(DocumentType type) => type switch
    {
        DocumentType.AcknowledgementReceipt => "AR#",
        DocumentType.DepositVoucher => "DEP#",
        DocumentType.CashCheckVoucher => "CV#",
        DocumentType.JournalVoucher => "JV#",
        DocumentType.Invoice => "INV#",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    public static string Format(DocumentType type, long sequence) => Prefix(type) + Format(sequence);

    public static bool TryParse(DocumentType type, string? value, out long sequence)
    {
        sequence = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim().ToUpperInvariant();
        var prefix = Prefix(type);
        if (text.StartsWith(prefix, StringComparison.Ordinal)) text = text[prefix.Length..];
        return IsValidPhysicalReceipt(text) && long.TryParse(text, out sequence) && sequence > 0;
    }

    public static bool IsValid(DocumentType type, string? value) => TryParse(type, value, out _);
}

public static class Money
{
    public static decimal RequirePositive(decimal amount, string parameterName = "amount") =>
        amount > 0m ? decimal.Round(amount, 2, MidpointRounding.AwayFromZero)
                    : throw new ArgumentOutOfRangeException(parameterName, "Amount must be positive.");
}
