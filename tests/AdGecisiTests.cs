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
            Assert.Contains(d.Dizinler.Keys, k => k.StartsWith(Path.Combine(yedek, AdGecisi.EskiAd + "-"), StringComparison.Ordinal));
            Assert.Contains(log, s => s.StartsWith("Eski veri dizini yedeğe taşındı"));

            // Eski kök kalmadıysa yeniden çalıştırma bir şey yapmaz.
            AdGecisi.EskiyiYedegeAl(d, Eski, yedek, log.Add);
            Assert.Equal(new[] { "taşı" }, d.Islemler);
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
        [InlineData(true, false, 0, false)]
        [InlineData(false, false, 1, false)]
        [InlineData(false, true, 1, true)]
        public void SshGecisiIsaretleTekKezCalisir(bool isaretVar, bool basarili, int cagri, bool isaretlendi)
        {
            int sayi = 0;
            bool isaret = false;
            AdGecisi.Ssh(() => isaretVar, () => isaret = true, () => { sayi++; return basarili; });
            Assert.Equal(cagri, sayi);
            Assert.Equal(isaretlendi, isaret);
        }
    }
}
