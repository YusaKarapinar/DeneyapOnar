using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace KartOnar.Tests
{
    public class SorunBildirimiTests
    {
        private static BildirimBilgisi Bilgi(string log) => new BildirimBilgisi
        {
            Bilgisayar = "ATOLYE-07",
            Surum = "0.1.0",
            Windows = "Windows 11 24H2 build 26200.7462",
            Log = log,
            Satirlar = new List<(string, string, string)>
            {
                ("CP210x", "Hata", "Sürücü bulunamadı."),
                ("deneyap:esp32", "Tamam", "Kurulu: 2.1.1 • Hedef: 2.1.1"),
                ("Profil", "Uyari", @"Yönetici profili kullanılıyor: CASPER\ogrenci • C:\Users\ogrenci"),
            },
            Hesaplar = new List<string> { @"CASPER\ogrenci", @"ATOLYE-07\Eğitmen" },
            Yollar = new List<string> { @"D:\Profiller\ozel.hesap" },
        };

        private static string Coz(string url, string alan)
        {
            var sorgu = url.Substring(url.IndexOf('?') + 1).Split('&');
            var deger = sorgu.Single(p => p.StartsWith(alan + "=")).Substring(alan.Length + 1);
            return Uri.UnescapeDataString(deger);
        }

        [Fact]
        public void YalnizHaricTutulmayanEnYeniOturumSecilir()
        {
            var zaman = new DateTime(2026, 1, 1);
            var onceki = Oturum.LogAdi(zaman);
            var simdiki = Oturum.LogAdi(zaman.AddMilliseconds(1));
            var diger = new[] { "tunel.log", "20991231-235959-999-gecersiz.log", simdiki };
            Assert.Null(SorunBildirimi.OncekiLogYolu(diger, simdiki));
            Assert.Equal(onceki, SorunBildirimi.OncekiLogYolu(
                diger.Append(onceki).Append(Oturum.LogAdi(zaman.AddDays(-1))), simdiki.ToUpperInvariant()));
        }

        [Fact]
        public void KirpilanGunlugunYarimSatiriAtilir()
        {
            string Oku(string metin) => SorunBildirimi.LogSonu(new MemoryStream(Encoding.UTF8.GetBytes(metin)));
            var son = "K7M2QX\r\n" + new string('a', 65536 - 8);
            Assert.Equal(son, Oku(son));
            Assert.Equal(son.Substring(8), Oku(GunlukSatiri.DestekKodu(son)));
        }

        [Fact]
        public void TaslaginHerBolumundeKodlarVeTunelGizlenir()
        {
            var b = Bilgi(GunlukSatiri.DestekKodu("ABC234") + "\n--hostname gizli-a.trycloudflare.com kullanici@GIZLI-B.TRYCLOUDFLARE.COM");
            b.Satirlar.Add((GunlukSatiri.LogGonderildi("XYZ789"), "Hata",
                "https://gizli-c.trycloudflare.com https://api.trycloudflare.com " + GunlukSatiri.DestekKodu("DEF567")));
            var taslak = Uri.UnescapeDataString(SorunBildirimi.Url(b));
            Assert.DoesNotContain("ABC234", taslak);
            Assert.DoesNotContain("XYZ789", taslak);
            Assert.DoesNotContain("DEF567", taslak);
            Assert.DoesNotContain("gizli-", taslak, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("https://api.trycloudflare.com", taslak);
        }

        [Fact]
        public void PaylasimKoduGunlukKesitindenTaslaginIcineGirmez()
        {
            var b = Bilgi("Log gönderildi: K7M2QX");
            Assert.DoesNotContain("K7M2QX", Coz(SorunBildirimi.Url(b), "body"));
            b.LogKodu = "K7M2QX";
            b.LogUrl = "https://ornek.test/log/K7M2QX";
            Assert.Contains(b.LogUrl, Coz(SorunBildirimi.Url(b), "body"));
        }

        [Theory]
        [InlineData(@"C:\Users\ali\AppData\Local", @"C:\Users\<kullanici>\AppData\Local")]
        [InlineData(@"c:/users/Ali Veli/Documents", @"c:/users/<kullanici>/Documents")]
        [InlineData(@"Profil: D:\Users\ayse | Hedef", @"Profil: D:\Users\<kullanici> | Hedef")]
        [InlineData(@"C:\Users\mehmet", @"C:\Users\<kullanici>")]
        [InlineData(@"\\?\C:\USERS\Zeynep\x.log", @"\\?\C:\USERS\<kullanici>\x.log")]
        [InlineData(@"C:\Kullanıcılar\öğrenci\a", @"C:\Kullanıcılar\<kullanici>\a")]
        [InlineData(@"Hedef kullanıcı: CASPER\ogrenci | Profil: C:\Users\ogrenci", @"Hedef kullanıcı: <kullanici> | Profil: C:\Users\<kullanici>")]
        [InlineData(@"casper\OGRENCI oturumu", @"<kullanici> oturumu")]
        [InlineData(@"D:\Profiller\ozel.hesap\AppData", @"<profil>\AppData")]
        [InlineData(@"\\sunucu\paylasim\ogrenci\x", @"\\sunucu\paylasim\<kullanici>\x")]
        [InlineData(@"Eğitmen olarak ATOLYE-07\Eğitmen girdi", @"Eğitmen olarak <kullanici> girdi")]
        public void KullaniciAdiVeProfilYoluGizlenir(string girdi, string beklenen)
        {
            Assert.Equal(beklenen, SorunBildirimi.Gizle(girdi, new[] { @"CASPER\ogrenci", @"ATOLYE-07\Eğitmen" },
                new[] { @"D:\Profiller\ozel.hesap" }));
        }

        [Theory]
        [InlineData("deneyap:esp32 | Tamam | Kurulu: 2.1.1")]
        [InlineData("Deneyap Kart 1A v2 • COM5")]
        [InlineData(@"ATOLYE-07 KartOnar 0.1.0 C:\Program Files\Arduino IDE")]
        public void IlgisizMetinKorunur(string girdi)
        {
            Assert.Equal(girdi, SorunBildirimi.Gizle(girdi, new[] { @"CASPER\ogrenci" }, Array.Empty<string>()));
        }

        [Fact]
        public void KodlamaTurkceVeSatirSonunuKorur()
        {
            Assert.Equal("%C3%BC%C4%9F%C4%B1%0A%20a-._~%2B%26%3D%23", SorunBildirimi.Kodla("üğı\n a-._~+&=#"));
            var metin = "Şimdi çalış\nığüöç ÜĞİŞÇÖ 😀 & = ? #";
            Assert.Equal(metin, Uri.UnescapeDataString(SorunBildirimi.Kodla(metin)));
        }

        [Fact]
        public void LinkGovdesiBeklenenAlanlariIcerir()
        {
            var url = SorunBildirimi.Url(Bilgi("2026-12-19T10:00:00 başla\r\nHedef kullanıcı: CASPER\\ogrenci | Profil: C:\\Users\\ogrenci\r\nIDE kuruluyor"));
            Assert.StartsWith("https://github.com/YusaKarapinar/KartOnar/issues/new?title=", url);
            Assert.DoesNotContain(" ", url);
            Assert.DoesNotContain("\n", url);
            var govde = Coz(url, "body");
            Assert.Contains("**Bilgisayar:** `ATOLYE-07`", govde);
            Assert.Contains("**KartOnar:** `0.1.0`", govde);
            Assert.Contains("**Windows:** `Windows 11 24H2 build 26200.7462`", govde);
            Assert.Contains("- **CP210x** • Hata • `Sürücü bulunamadı.`", govde);
            Assert.Contains("- **deneyap:esp32** • Tamam • `Kurulu: 2.1.1", govde);
            Assert.Contains("IDE kuruluyor", govde);
            Assert.Contains("- **Profil** • Uyari • `Yönetici profili kullanılıyor: <kullanici> • C:\\Users\\<kullanici>`", govde);
            Assert.Contains(@"Profil: C:\Users\<kullanici>" + "\n", govde);
            Assert.DoesNotContain("ogrenci |", govde);
            Assert.DoesNotContain(@"Users\ogrenci", govde);
            Assert.DoesNotContain("CASPER", govde);
            Assert.DoesNotContain("\r", govde);
            Assert.DoesNotContain("kırpıldı", govde);
            Assert.Equal("Sorun: ATOLYE-07 • CP210x, Profil", Coz(url, "title"));
        }

        [Fact]
        public void UzunLogSondanKirpilirVeBelirtilir()
        {
            var satirlar = Enumerable.Range(1, 5000).Select(i => $"satır {i:D5} çğıöşü C:\\Users\\ali\\x").ToArray();
            var url = SorunBildirimi.Url(Bilgi(string.Join("\r\n", satirlar)));
            Assert.InRange(url.Length, 6500, SorunBildirimi.UrlSiniri);
            var govde = Coz(url, "body");
            Assert.Contains("satır 05000", govde);
            Assert.DoesNotContain("satır 00001", govde);
            Assert.Matches(@"_Log kırpıldı: son \d+ / 5000 satır\._", govde);
            Assert.DoesNotContain(@"Users\ali", govde);
            Assert.Contains("- **CP210x** • Hata", govde);
        }

        [Fact]
        public void TekDevSatirVeUzunTeshisSinirdaKalir()
        {
            var bilgi = Bilgi(new string('ş', 100_000));
            for (int i = 0; i < 400; i++) bilgi.Satirlar.Add(("K" + i, "Hata", new string('ğ', 1000)));
            foreach (var sinir in new[] { SorunBildirimi.UrlSiniri, SorunBildirimi.QrSiniri, 1200 })
            {
                var url = SorunBildirimi.Url(bilgi, sinir);
                Assert.True(url.Length <= sinir, url.Length + " > " + sinir);
                Assert.Contains("Teşhis kırpıldı", Coz(url, "body"));
            }
        }

        [Fact]
        public void TarayiciLinkiKisaTamLinkUzun()
        {
            var bilgi = Bilgi(string.Join("\n", Enumerable.Range(0, 5000).Select(i => "günlük satırı " + i)));
            var tam = SorunBildirimi.Url(bilgi);
            var kisa = SorunBildirimi.Url(bilgi, SorunBildirimi.TarayiciSiniri);
            Assert.Equal(2000, SorunBildirimi.TarayiciSiniri);
            Assert.InRange(kisa.Length, 1500, SorunBildirimi.TarayiciSiniri);
            Assert.InRange(tam.Length, SorunBildirimi.TarayiciSiniri + 1, SorunBildirimi.UrlSiniri);
            Assert.True(SorunBildirimi.QrSiniri <= SorunBildirimi.TarayiciSiniri);
            Assert.Contains("günlük satırı 4999", Coz(kisa, "body"));
        }

        [Fact]
        public void KisaltmaVekilCiftiBolmez()
        {
            var bilgi = Bilgi("");
            bilgi.Satirlar.Add(("Uzun", "Hata", new string('a', 299) + "😀" + new string('b', 50)));
            var govde = Coz(SorunBildirimi.Url(bilgi), "body");
            Assert.DoesNotContain("\uFFFD", govde);
            Assert.Contains(new string('a', 299) + "…", govde);
        }

        [Theory]
        [InlineData(@"C:\Users\Ali Veli dosyası bulunamadı", @"C:\Users\<kullanici> dosyası bulunamadı")]
        [InlineData(@"C:\Users\Ali Veli\AppData", @"C:\Users\<kullanici>\AppData")]
        // Bilinmeyen boşluklu ad: sonu anlaşılamaz, satır sonuna kadar gizlenir (sızıntı yok).
        [InlineData(@"C:\Users\Ayşe Nur dosyası", @"C:\Users\<kullanici>")]
        public void BoslukluAdBilinenleSinirlanir(string girdi, string beklenen)
        {
            Assert.Equal(beklenen, SorunBildirimi.Gizle(girdi, new[] { @"PC\Ali Veli" }, Array.Empty<string>()));
        }

        [Fact]
        public void BosLogVeTeshisIleCalisir()
        {
            var bilgi = Bilgi("");
            bilgi.Satirlar.Clear();
            var govde = Coz(SorunBildirimi.Url(bilgi), "body");
            Assert.Contains("_Teşhis yok._", govde);
            Assert.Contains("_Log yok._", govde);
        }

        [Fact]
        public void QrLinkiQrKodaSigar()
        {
            var url = SorunBildirimi.Url(Bilgi(string.Join("\n", Enumerable.Range(0, 3000).Select(i => "günlük " + i))),
                SorunBildirimi.QrSiniri);
            var q = QrKod.Kodla(Encoding.UTF8.GetBytes(url), SorunBildirimi.QrSurumu);
            Assert.True(q.Surum <= SorunBildirimi.QrSurumu);
            Assert.Equal(1732, SorunBildirimi.QrSiniri);
        }
    }
}
