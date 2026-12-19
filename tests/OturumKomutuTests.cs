using System;
using System.IO;
using System.Text;
using Xunit;

namespace DeneyapOnar
{
    public class OturumKomutuTests
    {
        [Theory]
        [InlineData(0)]
        [InlineData(17762)]
        public void EskiVeyaBilinmeyenSurumdePowerShellGizliBaslar(int build)
        {
            var komut = OturumKomutu.Hazirla("sys", "cli", "list", "log", build);
            Assert.Equal(Path.Combine("sys", @"WindowsPowerShell\v1.0\powershell.exe"), komut.Yol);
            Assert.StartsWith("-WindowStyle Hidden -NoProfile -NonInteractive -EncodedCommand ", komut.Argumanlar);
        }

        [Fact]
        public void CikisKoduEksikVeyaGecersizseBasariDonmez()
        {
            string yol = Path.GetTempFileName();
            try
            {
                File.WriteAllText(yol, "1603\r\n");
                Assert.Equal(1603, OturumKomutu.KodOku(yol));
                File.WriteAllText(yol, "bozuk");
                Assert.Throws<InvalidDataException>(() => OturumKomutu.KodOku(yol));
            }
            finally { File.Delete(yol); }
            Assert.Throws<FileNotFoundException>(() => OturumKomutu.KodOku(yol));
        }

        [Theory]
        [InlineData(3, 267011, false)]
        [InlineData(2, 0, false)]
        [InlineData(4, 0, false)]
        [InlineData(3, 0, true)]
        [InlineData(3, 1, true)]
        public void GorevSonucu(int durum, int kod, bool bitti) =>
            Assert.Equal(bitti, OturumKomutu.GorevBitti(durum, kod));

        [Fact]
        public void KonsolsuzOturumCiktilariVeCikisKodunuKorur()
        {
            const string sistem = @"C:\Windows Test\System32";
            var komut = OturumKomutu.Hazirla(sistem, @"C:\Ali'nin yolu\cli.exe", "core list", @"C:\Özel Alan\sonuç", 17763);
            Assert.Equal(Path.Combine(sistem, "conhost.exe"), komut.Yol);
            var ps = Path.Combine(sistem, @"WindowsPowerShell\v1.0\powershell.exe");
            var bas = "--headless \"" + ps + "\" -NoProfile -NonInteractive -EncodedCommand ";
            Assert.StartsWith(bas, komut.Argumanlar);
            var betik = Encoding.Unicode.GetString(Convert.FromBase64String(komut.Argumanlar.Substring(bas.Length)));
            Assert.Contains(@"-FilePath 'C:\Ali''nin yolu\cli.exe' -ArgumentList 'core list'", betik);
            Assert.Contains("-NoNewWindow -Wait -PassThru", betik);
            Assert.Contains(@"-RedirectStandardOutput 'C:\Özel Alan\sonuç.out'", betik);
            Assert.Contains(@"-RedirectStandardError 'C:\Özel Alan\sonuç.err'", betik);
            Assert.Contains(@"Set-Content -LiteralPath 'C:\Özel Alan\sonuç.kod' -Encoding ASCII -Value $p.ExitCode", betik);
            Assert.EndsWith("exit $p.ExitCode", betik);
        }
    }
}
