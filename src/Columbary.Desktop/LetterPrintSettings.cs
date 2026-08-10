using System.Printing;
using System.Windows.Controls;

namespace Columbary.Desktop;

internal static class LetterPrintSettings
{
    public const double PortraitWidth=816;
    public const double PortraitHeight=1056;

    public static void Apply(PrintDialog dialog,bool landscape=false)
    {
        try
        {
            var ticket=dialog.PrintTicket??new PrintTicket();
            ticket.PageMediaSize=new PageMediaSize(PageMediaSizeName.NorthAmericaLetter);
            ticket.PageOrientation=landscape?PageOrientation.Landscape:PageOrientation.Portrait;
            dialog.PrintTicket=ticket;
        }
        catch
        {
            // Some legacy dot-matrix drivers reject programmatic ticket properties.
            // The FlowDocument remains sized to Letter and the driver dialog can still be used.
        }
    }
}
