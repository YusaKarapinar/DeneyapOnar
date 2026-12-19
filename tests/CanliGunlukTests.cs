using System;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace DeneyapOnar
{
    public class CanliGunlukTests
    {
        [Fact]
        public async Task EszamanliYazilanUzunKayitlarEksiksizAktarilir()
        {
            var log = new CanliGunluk();
            var satir = new string('x', 8191) + "🔧";
            var yazma = Task.Run(() => Parallel.For(0, 32, i => log.Ekle(satir + i)));
            var ekran = new StringBuilder();
            do
            {
                ekran.Append(log.Sonraki(8192));
                await Task.Yield();
            } while (!yazma.IsCompleted);
            await yazma;
            string parca;
            while ((parca = log.Sonraki(8192)).Length > 0) ekran.Append(parca);
            Assert.Equal(log.ToString(), ekran.ToString());
            var satirlar = ekran.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(32, satirlar.Length);
            for (int i = 0; i < 32; i++) Assert.Contains(satir + i, satirlar);
        }

        [Fact]
        public void ParcalarSiraliVeTekilKopyaEksiksiz()
        {
            var log = new CanliGunluk();
            log.Ekle("ab🔧cd\r\nef");
            Assert.Equal("ab", log.Sonraki(3));
            Assert.Equal("🔧cd", log.Sonraki(5));
            Assert.Equal("\r\nef" + Environment.NewLine, log.Sonraki(100));
            Assert.Empty(log.Sonraki(100));
            log.Ekle("son");
            Assert.Equal("son" + Environment.NewLine, log.Sonraki(100));
            Assert.Equal("ab🔧cd\r\nef" + Environment.NewLine + "son" + Environment.NewLine, log.ToString());
        }
    }
}
