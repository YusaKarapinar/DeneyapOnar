using System;
using System.IO;
using System.Text;

namespace KartOnar
{
    internal static class OturumKomutu
    {
        private static string Deger(string s) => "'" + s.Replace("'", "''") + "'";

        public static bool GorevBitti(int durum, int kod) => durum != 2 && durum != 4 &&
            kod != 0x41303 && kod != 0x41301 && kod != 0x41325;

        public static int KodOku(string yol)
        {
            if (!int.TryParse(HedefKilidi.MetinOku(yol), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out int kod))
                throw new InvalidDataException("CLI çıkış kodu geçersiz.");
            return kod;
        }

        public static (string Yol, string Argumanlar) Hazirla(string sistem, string exe, string arg, string cikti, int build)
        {
            // Görev Zamanlayıcı stdout/stderr döndürmez. Yönlendirmeyi sınırlı oturum yapar.
            string betik = "$ErrorActionPreference='Stop'; $p=Start-Process -FilePath " + Deger(exe) +
                " -ArgumentList " + Deger(arg) + " -NoNewWindow -Wait -PassThru -RedirectStandardOutput " +
                Deger(cikti + ".out") + " -RedirectStandardError " + Deger(cikti + ".err") +
                "; Set-Content -LiteralPath " + Deger(cikti + ".kod") + " -Encoding ASCII -Value $p.ExitCode; exit $p.ExitCode";
            var ps = Path.Combine(sistem, @"WindowsPowerShell\v1.0\powershell.exe");
            string argumanlar = "-NoProfile -NonInteractive -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(betik));
            if (build < 17763) return (ps, "-WindowStyle Hidden " + argumanlar);
            return (Path.Combine(sistem, "conhost.exe"), "--headless \"" + ps + "\" " + argumanlar);
        }
    }
}
