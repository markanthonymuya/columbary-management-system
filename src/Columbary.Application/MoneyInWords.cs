namespace Columbary.Application;

public static class MoneyInWords
{
    private static readonly string[] Ones = { "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen" };
    private static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

    public static string PhilippinePeso(decimal amount)
    {
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        var pesos = decimal.ToInt64(decimal.Truncate(amount));
        var centavos = (int)((amount - pesos) * 100);
        var result = $"{Words(pesos)} Peso{(pesos == 1 ? "" : "s")}";
        if (centavos > 0) result += $" and {Words(centavos)} Centavo{(centavos == 1 ? "" : "s")}";
        return result + " Only";
    }

    public static string PhilippinePesoWithFraction(decimal amount)
    {
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        var pesos = decimal.ToInt64(decimal.Truncate(amount));
        var centavos = (int)((amount - pesos) * 100);
        return $"{Words(pesos)} Peso{(pesos == 1 ? "" : "s")} & {centavos:00}/100 Only";
    }

    private static string Words(long n)
    {
        if (n == 0) return "Zero";
        if (n < 20) return Ones[n];
        if (n < 100) return Tens[n / 10] + (n % 10 > 0 ? " " + Words(n % 10) : "");
        if (n < 1000) return Words(n / 100) + " Hundred" + (n % 100 > 0 ? " " + Words(n % 100) : "");
        if (n < 1_000_000) return Words(n / 1000) + " Thousand" + (n % 1000 > 0 ? " " + Words(n % 1000) : "");
        if (n < 1_000_000_000) return Words(n / 1_000_000) + " Million" + (n % 1_000_000 > 0 ? " " + Words(n % 1_000_000) : "");
        return Words(n / 1_000_000_000) + " Billion" + (n % 1_000_000_000 > 0 ? " " + Words(n % 1_000_000_000) : "");
    }
}
