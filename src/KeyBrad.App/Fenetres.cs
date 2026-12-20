using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KeyBrad.App;

internal static partial class Fenetres
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int n);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int pid);

    /// <summary>Barre de titre de la même teinte que la fenêtre.</summary>
    public static void Assombrir(Window f) => f.SourceInitialized += (_, _) =>
    {
        var h = new WindowInteropHelper(f).Handle;
        int sombre = 1, fond = 0x1B1816, texte = 0xA3A099;
        DwmSetWindowAttribute(h, 20, ref sombre, 4);
        DwmSetWindowAttribute(h, 35, ref fond, 4);
        DwmSetWindowAttribute(h, 36, ref texte, 4);
    };

    /// <summary>Seul le programme que l'on vient de lancer peut passer devant : il transmet ce droit.</summary>
    public static void CederLePremierPlan() => AllowSetForegroundWindow(-1);
}
