using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class IniciarComWindows
{
    public static void Run()
    {
        string user = "PC\\usuario";
        string exe = @"C:\Pasta Com Espaço & Acento\MelhoraAi.exe";
        string xml = AutoStart.BuildXml(exe, user);
        T.Assert(xml.StartsWith("<?xml") && xml.Contains("&amp; Acento") && xml.Contains("<RunLevel>HighestAvailable</RunLevel>"));
    }
}
