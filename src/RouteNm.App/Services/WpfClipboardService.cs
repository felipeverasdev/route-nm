using System.Runtime.InteropServices;
using System.Windows;

namespace RouteNm.App.Services;

public sealed class WpfClipboardService : IClipboardService
{
    public bool TrySetText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (COMException) when (attempt < 2)
            {
                Thread.Sleep(25);
            }
            catch (COMException)
            {
                return false;
            }
        }

        return false;
    }
}
