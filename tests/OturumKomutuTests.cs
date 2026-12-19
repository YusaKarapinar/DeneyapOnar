using System;
using System.IO;
using System.Text;
using Xunit;

namespace DeneyapOnar
{
    public class OturumKomutuTests
    {
        [Fact]
        public void KonsolsuzOturumCiktilariVeCikisKodunuKorur()
        {
            const string sistem = @"C:\Windows Test\System32";
            var komut = OturumKomutu.Hazirla(sistem, @"C:\Ali'nin yolu\cli.exe", "core list", @"C:\Özel Alan\sonuç");
            Assert.Equal(Path.Combine(sistem, "conhost.exe"), komut.Yol);
            var ps = Path.Combine(sistem, @"WindowsPowerShell\v1.0\powershell.exe");
            var bas = "--headless \"" + ps + "\" -NoProfile -NonInteractive -EncodedCommand ";
            Assert.StartsWith(bas, komut.Argumanlar);
            var betik = Encoding.Unicode.GetString(Convert.FromBase64String(komut.Argumanlar.Substring(bas.Length)));
            Assert.Contains(@"-FilePath 'C:\Ali''nin yolu\cli.exe' -ArgumentList 'core list'", betik);
            Assert.Contains("-NoNewWindow -Wait -PassThru", betik);
            Assert.Contains(@"-RedirectStandardOutput 'C:\Özel Alan\sonuç.out'", betik);
            Assert.Contains(@"-RedirectStandardError 'C:\Özel Alan\sonuç.err'", betik);
            Assert.EndsWith("exit $p.ExitCode", betik);
        }
    }
}
