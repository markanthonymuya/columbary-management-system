using System.Text;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

internal sealed record InvoiceEmailMessage(string Subject,string Body);
internal static class InvoiceEmailTemplate
{
 public static InvoiceEmailMessage Create(DonorInvoice invoice,OrganizationProfile organization,string staffName,decimal? assessedAmount=null,decimal? paymentsApplied=null)
 {
  var body=new StringBuilder();body.AppendLine(DateTime.Today.ToString("MMMM d, yyyy")).AppendLine().AppendLine($"Dear Mr./Ms. {invoice.DonorName??"Donor"},").AppendLine().AppendLine($"Greetings from {organization.Name}.").AppendLine();
  body.AppendLine($"This is a reminder regarding Invoice {invoice.InvoiceNumber} for niche {NicheCode.Describe(invoice.NicheCode)}.")
      .AppendLine().AppendLine("========== INVOICE DETAILS ==========")
      .AppendLine($"INVOICE NUMBER: {invoice.InvoiceNumber}")
      .AppendLine($"Invoice date: {invoice.InvoiceDate:MMMM d, yyyy}")
      .AppendLine($"Niche: {NicheCode.Describe(invoice.NicheCode)}");
  foreach(var line in invoice.Lines)body.AppendLine($"{line.Description}: {line.AmountDisplay}");
  if(assessedAmount is{} assessed)body.AppendLine($"Annual maintenance fee: {assessed:₱#,##0.00}");
  if(paymentsApplied is{} applied)body.AppendLine($"Payments applied: {applied:₱#,##0.00}");
  body.AppendLine($"*** CURRENT BALANCE DUE: {invoice.TotalDisplay} ***")
      .AppendLine($"*** DUE DATE: {invoice.DueDate:MMMM d, yyyy} ***")
      .AppendLine($"In words: {MoneyInWords.PhilippinePeso(invoice.Total)}")
      .AppendLine().AppendLine($"When making payment, please use {invoice.InvoiceNumber} as your reference. If payment has recently been made and is still being processed, kindly disregard this reminder or contact the parish office.")
      .AppendLine().AppendLine("Thank you,").AppendLine(staffName).AppendLine(organization.Name);
  return new InvoiceEmailMessage($"Invoice {invoice.InvoiceNumber} – {organization.Name} – Due {invoice.DueDate:MMM d, yyyy}",body.ToString());
 }
}
