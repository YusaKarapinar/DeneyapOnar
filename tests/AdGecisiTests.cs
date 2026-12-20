using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace KartOnar
{
    public class AdGecisiTests
    {
        private const string Eski = @"C:\ProgramData\DeneyapOnar";
        private const string Yeni = @"C:\ProgramData\KartOnar";

        private sealed class SahteDizin : IGecisDizini
        {
            // Yol → güvenilir mi
            public readonly Dictionary<string, bool> Dizinler = new();
            public readonly List<string> Islemler = new();
            public Exception TasimaHatasi;

            public bool Var(string yol) => Dizinler.ContainsKey(yol);
            public bool Guvenilir(string yol) => Dizinler[yol];

            public void Ayir(string yol)
            {
                Islemler.Add("ayır " + yol);
                Dizinler.Remove(yol);
                Dizinler[yol + ".bak"] = true;
            }

            public void Tasi(string kaynak, string hedef)
            {
                Islemler.Add("taşı");
                if (TasimaHatasi != null) throw TasimaHatasi;
                Dizinler[hedef] = Dizinler[kaynak];
                Dizinler.Remove(kaynak);
            }

            public void Kilitle(string yol) => Islemler.Add("kilitle " + yol);
        }

        private sealed class SahteIsaret : IGecisIsareti
        {
            public IsaretDurumu Durum;
            public bool YazmaHatasi;
            public readonly List<string> Islemler = new();
            public IsaretDurumu Oku() => Durum;

            public void Kaldir()
            {
                Islemler.Add("kaldır");
                Durum = IsaretDurumu.Yok;
            }

            public void Yaz()
            {
                Islemler.Add("yaz");
                if (YazmaHatasi) throw new UnauthorizedAccessException("dizin");
                Durum = IsaretDurumu.Guvenilir;
            }
        }

        [Fact]
        public void YalnizEskiKokVarsaTasinir()
        {
            var d = new SahteDizin();
            d.Dizinler[Eski] = true;
            var log = new List<string>();
            Assert.True(AdGecisi.VeriDizini(d, Eski, Yeni, log.Add));
            Assert.Equal(new[] { Yeni }, d.Dizinler.Keys);
            Assert.Contains(log, s => s.StartsWith("Veri dizini taşındı"));

            // Tekrar çalıştırma bir şey yapmaz.
            Assert.False(AdGecisi.VeriDizini(d, Eski, Yeni, log.Add));
            Assert.Equal(new[] { "taşı" }, d.Islemler);
        }

        [Fact]
        public void EskiKokYoksaHicbirSeyYapilmaz()
        {
            var d = new SahteDizin();
            var log = new List<string>();
            Assert.False(AdGecisi.VeriDizini(d, Eski, Yeni, log.Add));
            Assert.Empty(d.Islemler);
            Assert.Empty(log);
        }

        [Fact]
        public void IkiKokVarsaEskisiYeniKokunYedeginePaketlenir()
        {
            // Örneğin taşıma başarısız olduktan sonra kapatma yolu yeni kökü oluşturdu.
            var d = new SahteDizin();
            d.Dizinler[Eski] = true;
            d.Dizinler[Yeni] = true;
            var log = new List<string>();
            Assert.False(AdGecisi.VeriDizini(d, Eski, Yeni, log.Add));
            Assert.Empty(d.Islemler);

            var yedek = Path.Combine(Yeni, "yedek");
            AdGecisi.EskiyiYedegeAl(d, Eski, yedek, log.Add);
            Assert.False(d.Dizinler.ContainsKey(Eski));
            // Taşınan ağaç yedekte kilitlenir; eski ACL'den kalan izinler sürmez.
            Assert.Equal(new[] { "taşı", "kilitle " + Assert.Single(d.Dizinler.Keys, k => k != Yeni) }, d.Islemler);
            Assert.Contains(d.Dizinler.Keys, k => k.StartsWith(Path.Combine(yedek, AdGecisi.EskiAd + "-"), StringComparison.Ordinal));
            Assert.Contains(log, s => s.StartsWith("Eski veri dizini yedeğe taşındı"));

            // Eski kök kalmadıysa yeniden çalıştırma bir şey yapmaz.
            AdGecisi.EskiyiYedegeAl(d, Eski, yedek, log.Add);
            Assert.Equal(2, d.Islemler.Count);
        }

        [Fact]
        public void YedegeAlmaHatasiYalnizGunlugeYazilir()
        {
            var d = new SahteDizin { TasimaHatasi = new IOException("kilitli") };
            d.Dizinler[Eski] = true;
            var log = new List<string>();
            AdGecisi.EskiyiYedegeAl(d, Eski, Path.Combine(Yeni, "yedek"), log.Add);
            Assert.True(d.Dizinler.ContainsKey(Eski));
            Assert.Contains(log, s => s.StartsWith("Eski veri dizini yedeğe taşınamadı") && s.EndsWith("kilitli"));

            d.Dizinler[Eski] = false;
            AdGecisi.EskiyiYedegeAl(d, Eski, Path.Combine(Yeni, "yedek"), log.Add);
            Assert.Equal("ayır " + Eski, d.Islemler[^1]);
        }

        [Fact]
        public void GuvenilmeyenVeyaBaglantiliEskiKokTasinmazAyrilir()
        {
            // Öğrencinin önceden oluşturduğu veya bağlantı olan eski kök, korumalı yeni köke taşınmaz.
            var d = new SahteDizin();
            d.Dizinler[Eski] = false;
            var log = new List<string>();
            Assert.False(AdGecisi.VeriDizini(d, Eski, Yeni, log.Add));
            Assert.Equal(new[] { "ayır " + Eski }, d.Islemler);
            Assert.False(d.Dizinler.ContainsKey(Yeni));
            Assert.Contains(log, s => s.Contains("güvenilir değil"));
        }

        [Theory]
        [InlineData(typeof(IOException))]
        [InlineData(typeof(UnauthorizedAccessException))]
        public void TasimaHatasiIletilirVeSonrakiAcilistaYinelenir(Type tur)
        {
            var d = new SahteDizin { TasimaHatasi = (Exception)Activator.CreateInstance(tur, "kilitli") };
            d.Dizinler[Eski] = true;
            var hata = Assert.Throws<IOException>(() => AdGecisi.VeriDizini(d, Eski, Yeni, _ => { }));
            Assert.Contains(Eski, hata.Message);
            Assert.Contains("kilitli", hata.Message);
            Assert.True(d.Dizinler.ContainsKey(Eski));
            Assert.False(d.Dizinler.ContainsKey(Yeni));

            d.TasimaHatasi = null;
            Assert.True(AdGecisi.VeriDizini(d, Eski, Yeni, _ => { }));
            Assert.Equal(new[] { Yeni }, d.Dizinler.Keys);
        }

        [Theory]
        [InlineData(IsaretDurumu.Guvenilir, true, 0, "")]
        [InlineData(IsaretDurumu.Yok, false, 1, "")]
        [InlineData(IsaretDurumu.Yok, true, 1, "yaz")]
        // Öğrencinin önceden koyduğu dosya, dizin veya bağlantı geçişi engelleyemez.
        [InlineData(IsaretDurumu.Guvenilmez, true, 1, "kaldır yaz")]
        [InlineData(IsaretDurumu.Guvenilmez, false, 1, "kaldır")]
        public void SshGecisiYalnizGuvenilirIsaretleAtlanir(IsaretDurumu durum, bool basarili, int cagri, string islemler)
        {
            int sayi = 0;
            var isaret = new SahteIsaret { Durum = durum };
            var log = new List<string>();
            AdGecisi.Ssh(isaret, () => { sayi++; return basarili; }, log.Add);
            Assert.Equal(cagri, sayi);
            Assert.Equal(islemler, string.Join(" ", isaret.Islemler));
            Assert.Equal(durum == IsaretDurumu.Guvenilmez, log.Exists(s => s.StartsWith("Güvenilmeyen geçiş işareti")));
        }

        [Fact]
        public void IsaretYazilamazsaHazirlikKirilmazGecisYinelenir()
        {
            var isaret = new SahteIsaret { YazmaHatasi = true };
            var log = new List<string>();
            int sayi = 0;
            AdGecisi.Ssh(isaret, () => { sayi++; return true; }, log.Add);
            Assert.Contains(log, s => s.StartsWith("Geçiş işareti yazılamadı") && s.EndsWith("dizin"));
            isaret.YazmaHatasi = false;
            AdGecisi.Ssh(isaret, () => { sayi++; return true; }, log.Add);
            Assert.Equal(2, sayi);
            Assert.Equal(IsaretDurumu.Guvenilir, isaret.Durum);
        }

        [Fact]
        public void OlusturulanKokBaglantiVeyaGuvenilmezseDurulur()
        {
            // Denetim ile CreateDirectory arasında konan bağlantı veya öğrenci dizini sahiplenilmez.
            var d = new SahteDizin();
            d.Dizinler[Yeni] = false;
            var hata = Assert.Throws<UnauthorizedAccessException>(() => AdGecisi.KokuDogrula(d, Yeni));
            Assert.Contains(Yeni, hata.Message);
            Assert.Empty(d.Islemler);
            d.Dizinler[Yeni] = true;
            AdGecisi.KokuDogrula(d, Yeni);
        }
    }
}
