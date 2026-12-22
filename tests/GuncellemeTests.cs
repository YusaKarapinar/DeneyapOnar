using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Xunit;

namespace KartOnar
{
    public class GuncellemeTests : IDisposable, IGuncellemeOrtami
    {
        private readonly string kok = Directory.CreateTempSubdirectory().FullName;
        private const string Dosya = "KartOnar.exe";
        private const string Adres = "https://github.com/YusaKarapinar/KartOnar/releases/download/";
        private static readonly byte[] Yeni = Encoding.UTF8.GetBytes("yeni");
        private static readonly string Sha = Convert.ToHexString(SHA256.HashData(Yeni));
        private string hata;
        private bool yoklandi, baslatildi;
        private string calisanAd = Dosya;

        public string MevcutSurum => "0.1.0";
        public string MevcutExeYolu => Path.Combine(kok, calisanAd);
        public string OnbellekDizini => Path.Combine(kok, "cache");
        public bool Cevrimdisi => true;
        public void Dispose() => Directory.Delete(kok, true);

        private static string Yayin(string tag = "v0.2.0", bool taslak = false, bool ozet = true)
        {
            object Varlik(string ad) => new { name = ad, browser_download_url = Adres + tag + "/" + ad, size = 4 };
            return JsonSerializer.Serialize(new
            {
                tag_name = tag,
                draft = taslak,
                prerelease = tag.Contains('-'),
                assets = ozet ? new[] { Varlik(Dosya), Varlik(Dosya + ".sha256") } : new[] { Varlik(Dosya) }
            });
        }

        private string liste;
        private int listeIstegi;

        string IGuncellemeOrtami.JsonGetir(Uri url, CancellationToken iptal)
        {
            if (url.AbsoluteUri == Guncelleme.Api)
            {
                listeIstegi++;
                return liste;
            }
            if (url.AbsoluteUri == Guncelleme.Api + "/latest")
                return hata == "eski" ? Yayin("v0.1.0", ozet: false) : Yayin();
            Assert.Equal(Adres + "v0.2.0/" + Dosya + ".sha256", url.AbsoluteUri);
            return hata == "sha" ? new string('0', 64) : Sha;
        }

        void IGuncellemeOrtami.Indir(Uri url, Stream hedef, Action<long, long?> ilerleme, CancellationToken iptal)
        {
            Assert.Equal(Adres + "v0.2.0/" + Dosya, url.AbsoluteUri);
            hedef.Write(Yeni);
            if (hata == "ağ") throw new IOException();
        }

        string IGuncellemeOrtami.SurumYokla(string exeYolu)
        {
            yoklandi = true;
            Assert.Equal(Yeni, File.ReadAllBytes(exeYolu));
            Assert.Equal("eski", File.ReadAllText(MevcutExeYolu));
            Assert.False(File.Exists(MevcutExeYolu + ".old"));
            if (hata == "SAC") throw new Win32Exception(4551);
            if (hata == "izin") throw new UnauthorizedAccessException();
            return hata == "sürüm" ? "0.2.1" : "0.2.0";
        }

        void IGuncellemeOrtami.YeniSureciBaslat(string exeYolu)
        {
            baslatildi = true;
            Assert.Equal(MevcutExeYolu, exeYolu);
            Assert.Equal(Yeni, File.ReadAllBytes(exeYolu));
            if (hata == "başlat") throw new Win32Exception(5);
        }

        [Theory]
        [InlineData("0.2.0", "0.1.9", 1)]
        [InlineData("0.10.0", "0.2.0", 1)]
        [InlineData("0.2.0", "0.2.0-rc.1", 1)]
        [InlineData("0.2.0-beta.10", "0.2.0-beta.2", 1)]
        [InlineData("v0.2.0+abc123", "0.2.0", 0)]
        [InlineData("1.0.0-1", "1.0.0-alpha", -1)]
        public void SemVer(string a, string b, int fark) =>
            Assert.Equal(fark, Math.Sign(Guncelleme.SurumKarsilastir(a, b)));

        [Fact]
        public void TaslagiAtlarEnYuksekSurumuSecer()
        {
            var liste = "[" + Yayin("v2.0.0", true) + "," + Yayin() + "," + Yayin("v1.0.0-rc.1") + "]";
            Assert.Equal("1.0.0-rc.1", Guncelleme.ReleaseAyristir(liste, true).Surum);
            Assert.Null(Guncelleme.ReleaseAyristir(Yayin("v1.0.0-rc.1"), false));
            hata = "eski";
            Assert.False(Guncelleme.KontrolEt(this, false, default).GuncellemeVar);
        }

        [Fact]
        public void KararliSurumVeAtlananNotlarTekIstektenOkunur()
        {
            string Not(string tag, string body, bool taslak = false, bool on = false)
            {
                var yayin = JsonNode.Parse(Yayin(tag, taslak));
                yayin["body"] = body;
                yayin["prerelease"] = on;
                return yayin.ToJsonString();
            }
            const string son = "\r\n\r\n\r\n**Full Changelog**: https://github.com/x/compare/a...b";
            string Madde(string metin) => "* " + metin + " by @Biri in https://github.com/YusaKarapinar/KartOnar/pull/85";
            liste = "[" + string.Join(",", Not("v0.1.0", Madde("Kurulu")),
                Not("v0.1.5", "## What's Changed\r\n" + Madde("Canlı liste (#80)") + "\r\n" + Madde("Hız (#81) (#86)") + son),
                Not("v0.2.0", "- Elle yazılmış not"), Not("v0.1.6", son), Not("v0.3.0", Madde("Taslak"), taslak: true),
                Not("v0.1.8-rc.1", Madde("Ön sürüm"), on: true), Not("v0.4.0-rc.1", Madde("Yeni ön sürüm"), on: true),
                Not("v0.5.0", Madde("İşaretli ön sürüm"), on: true), Not("pilot-1", Madde("Bozuk")), "null") + "]";

            var sonuc = Guncelleme.NotluKontrolEt(this, default);

            Assert.Equal("0.2.0", sonuc.YeniSurum.Surum);
            Assert.Equal(string.Join(Environment.NewLine, "v0.2.0", "• Elle yazılmış not", "", "v0.1.5", "• Canlı liste", "• Hız"),
                sonuc.Notlar);
            Assert.Equal(1, listeIstegi);

            liste = "[" + Not("v0.2.0", son) + "]";
            sonuc = Guncelleme.NotluKontrolEt(this, default);
            Assert.True(sonuc.GuncellemeVar);
            Assert.Null(sonuc.Notlar);

            liste = "[" + Not("v0.1.0", Madde("Kurulu")) + "]";
            Assert.False(Guncelleme.NotluKontrolEt(this, default).GuncellemeVar);
        }

        [Theory]
        [InlineData("https://", "http://")]
        [InlineData("github.com", "github.com.example.org")]
        [InlineData("YusaKarapinar", "baskasi")]
        [InlineData("download/v0.2.0", "download/v0.2.1")]
        public void GuvenilmeyenAdresiReddeder(string ara, string yerine) =>
            Assert.Throws<InvalidDataException>(() => Guncelleme.ReleaseAyristir(Yayin().Replace(ara, yerine), false));

        [Theory]
        [InlineData("https://release-assets.githubusercontent.com/a", true)]
        [InlineData("http://release-assets.githubusercontent.com/a", false)]
        [InlineData("https://release-assets.githubusercontent.com.example.org/a", false)]
        [InlineData("https://release-assets.githubusercontent.com:8080/a", false)]
        public void YalnizVarliktanGuvenilirSunucuyaYonlendirir(string adres, bool izin)
        {
            var hedef = new Uri(adres);
            Assert.Equal(izin, Guncelleme.GuvenilirYonlendirme(new Uri(Adres + "v0.2.0/" + Dosya), hedef));
            Assert.False(Guncelleme.GuvenilirYonlendirme(new Uri(Guncelleme.Api), hedef));
            Assert.False(Guncelleme.GuvenilirYonlendirme(hedef, hedef));
        }

        [Fact]
        public void OzetZorunluVeDosyaAdiDenetlenir()
        {
            Assert.Throws<InvalidDataException>(() => Guncelleme.ReleaseAyristir(Yayin(ozet: false), false));
            foreach (var ek in new[] { "", "  " + Dosya, " *" + Dosya })
                Assert.Equal(Sha, Guncelleme.Sha256Ayristir(Sha + ek + Environment.NewLine, Dosya));
            Assert.Throws<InvalidDataException>(() => Guncelleme.Sha256Ayristir(Sha.Substring(1), Dosya));
            Assert.Throws<InvalidDataException>(() => Guncelleme.Sha256Ayristir(Sha + "  başka.exe", Dosya));
        }

        [Fact]
        public void SistemVarsayilaniniVeTls13uKorur()
        {
            Assert.Equal(SecurityProtocolType.SystemDefault, Guncelleme.GuvenliProtokol(SecurityProtocolType.SystemDefault));
            Assert.Equal(SecurityProtocolType.Tls12, Guncelleme.GuvenliProtokol((SecurityProtocolType)192));
            Assert.Equal(SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13,
                Guncelleme.GuvenliProtokol(SecurityProtocolType.Tls13));
        }

        [Fact]
        public void BozukEtiketleriYalnizListedeAtlar()
        {
            var liste = "[null,{}," + Yayin("pilot-1") + "," + Yayin("v0.1") + "," + Yayin() + "]";
            Assert.Equal("0.2.0", Guncelleme.ReleaseAyristir(liste, true).Surum);
            Assert.Throws<InvalidDataException>(() => Guncelleme.ReleaseAyristir(Yayin("pilot-1"), false));
            Assert.Throws<InvalidDataException>(() => Guncelleme.ReleaseAyristir("null", false));
            Assert.Throws<InvalidDataException>(() => Guncelleme.ReleaseAyristir("null", true));
        }

        [Fact]
        public void ArtikKopyayiDegistirirVeBosSurumDizininiSiler()
        {
            File.WriteAllText(MevcutExeYolu + ".yeni", "yarım");
            Kur(false);
            Assert.Equal(Yeni, File.ReadAllBytes(MevcutExeYolu));
            Assert.Empty(Directory.GetFileSystemEntries(OnbellekDizini));
        }

        [Fact]
        public void EskiAdlaCalisanExeYeniAdliVarliklaYerindeGuncellenir()
        {
            calisanAd = AdGecisi.EskiAd + ".exe";
            Kur(true);
            Assert.True(baslatildi);
            Assert.Equal(Yeni, File.ReadAllBytes(Path.Combine(kok, calisanAd)));
            Assert.False(File.Exists(Path.Combine(kok, Dosya)));
            Assert.Throws<InvalidDataException>(() => Guncelleme.ReleaseAyristir(
                Yayin().Replace("\"" + Dosya, "\"" + calisanAd).Replace("/" + Dosya, "/" + calisanAd), false));
        }

        [Fact]
        public void GeriAlmadaGeciciKilidiYenidenDener()
        {
            File.WriteAllText(MevcutExeYolu + ".old", "eski");
            File.WriteAllBytes(MevcutExeYolu, Yeni);
            int sayi = 0;
            Guncelleme.GeriAl(MevcutExeYolu, true, new Win32Exception(4551), yol =>
            {
                if (++sayi == 1) throw new IOException("kilitli");
                File.Delete(yol);
            });
            Assert.Equal(2, sayi);
            Assert.Equal("eski", File.ReadAllText(MevcutExeYolu));
        }

        [Fact]
        public void KaliciKilitteYedegiVeAsilHatayiKorur()
        {
            var asil = new Win32Exception(4551);
            var eski = MevcutExeYolu + ".old";
            File.WriteAllText(eski, "eski");
            var sonuc = Assert.Throws<IOException>(() =>
                Guncelleme.GeriAl(MevcutExeYolu, true, asil, _ => throw new UnauthorizedAccessException()));
            Assert.Same(asil, sonuc.InnerException);
            Assert.Contains(eski, sonuc.Message);
            Assert.Equal("eski", File.ReadAllText(eski));
        }

        private void Kur(bool baslat)
        {
            File.WriteAllText(MevcutExeYolu, "eski");
            var sonuc = Guncelleme.KontrolEt(this, false, default);
            Guncelleme.Uygula(this, sonuc.YeniSurum, baslat, null, null, default);
        }

        [Theory]
        [InlineData("ağ", typeof(IOException), false)]
        [InlineData("sha", typeof(InvalidDataException), false)]
        [InlineData("SAC", typeof(InvalidOperationException), true)]
        [InlineData("izin", typeof(InvalidOperationException), true)]
        [InlineData("sürüm", typeof(InvalidOperationException), true)]
        [InlineData("başlat", typeof(Win32Exception), true)]
        public void HatadaEskiSurumuKorur(string neden, Type tur, bool yoklama)
        {
            hata = neden;
            Assert.Throws(tur, () => Kur(true));
            Assert.Equal(yoklama, yoklandi);
            Assert.Equal(neden == "başlat", baslatildi);
            Assert.Equal("eski", File.ReadAllText(MevcutExeYolu));
            Assert.Single(Directory.GetFiles(kok, "*", SearchOption.AllDirectories));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BasaridaYedekBirakir(bool baslat)
        {
            Kur(baslat);
            Assert.True(yoklandi);
            Assert.Equal(baslat, baslatildi);
            Assert.Equal(Yeni, File.ReadAllBytes(MevcutExeYolu));
            Assert.Equal("eski", File.ReadAllText(MevcutExeYolu + ".old"));
            Guncelleme.EskiKopyayiTemizle(MevcutExeYolu, null);
            Assert.Single(Directory.GetFiles(kok, "*", SearchOption.AllDirectories));
        }

        [Fact]
        public void KomutKipleri()
        {
            Assert.False(Secenekler.Oku(new[] { "--surum" }).Yazan);
            Assert.True(Secenekler.Oku(new[] { "--guncelle" }).Yazan);
            var kontrol = Secenekler.Oku(new[] { "--guncelle", "--on-surum", "--kontrol" });
            Assert.True(kontrol.OnSurum);
            Assert.False(kontrol.Yazan);
            Assert.Null(Secenekler.Oku(new[] { "--surum", "--kontrol" }));
            Assert.Null(Secenekler.Oku(new[] { "--guncelle", "--kontrol", "--kontrol" }));
            Assert.Null(Secenekler.Oku(new[] { "--guncelle", "--zorla" }));
        }
    }
}
