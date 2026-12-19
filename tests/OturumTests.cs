using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeneyapOnar;
using Xunit;

public class OturumTests
{
    private sealed class SahteSistem : ISistem
    {
        public Profil Hedef { get; set; }
        public HashSet<string> KuruluSuruculer = new HashSet<string>();
        public HashSet<string> KuruluPaketler = new HashSet<string>();
        public string[] SurucuEski = Array.Empty<string>();
        public string[] IdeSurum = new[] { "2.3.11" };
        public Port[] Aygitlar = Array.Empty<Port>();
        public bool IdeHata;

        public IEnumerable<string> SurucuSurumleri(string ad)
        {
            if (KuruluSuruculer.Contains(ad)) return new[] { Manifest.Oku().Bul(ad).version };
            if (SurucuEski.Contains(ad)) return new[] { "1.0.0.0" };
            return Array.Empty<string>();
        }

        public IEnumerable<Port> Portlar() => Aygitlar;
        public IEnumerable<IdeKurulum> IdeKurulumlari() => IdeHata ? throw new IOException("kayıt defteri okunamadı") : IdeSurum.Select(s => new IdeKurulum(null, s));
        public IEnumerable<string> PaketSurumleri(Paket paket) =>
            KuruluPaketler.Contains(paket.id) ? new[] { paket.version } : Array.Empty<string>();
    }

    private sealed class SahteOnarim : IOnarim
    {
        public readonly List<string> Calisan = new List<string>();
        public Action<string> OnarimSonrasi;
        public Func<string, bool> HataAt;
        public bool YenidenBaslat;
        public bool IdeSaglamDonus = true;

        private void Islet(string ad)
        {
            Calisan.Add(ad);
            if (HataAt != null && HataAt(ad)) throw new IOException(ad + " hatası");
            OnarimSonrasi?.Invoke(ad);
        }

        public void PortlariBosalt() => Islet("port");
        public void IdeKapat() { }
        public void AyarlariYedekle() => Islet("arduino-ide");
        public bool IdeSaglam() => IdeSaglamDonus;
        public string KurucuHazirla() => "ide.msi";
        public void Kaldir() { }
        public void Kur(string dosya) { }
        public void KartKur(Paket paket) => Islet(paket.id);
        public string SurucuHazirla(Paket paket) => paket.id + ".cab";
        public void SurucuKur(Paket paket, string cab) => Islet(paket.id);
    }

    private sealed class SahteOrtam : IOturumOrtami
    {
        public string MakineAdi => "ATOLYE-01";
        public string UygulamaSurumu => "0.1.0";
        public string LogDizini => "/tmp/deneyap-logs";
        public DateTime Zaman = new DateTime(2026, 12, 19, 10, 0, 0);
        public Profil Profil = new Profil("ogrenci", "S-1-5-21-1", "/home/ogrenci");
        public Func<Profil> ProfilSec;
        public Action HazirlaEylem;
        public readonly List<string> HazirlikSatirlari = new List<string>();
        public Action<string, string> DosyaYaz;
        public SahteSistem Sistem = new SahteSistem();
        public SahteOnarim Onarim = new SahteOnarim();
        public readonly List<(string Yol, string Satir)> Yazilanlar = new List<(string, string)>();

        public DateTime Simdi() => Zaman;
        public List<string> CalismaDiziniHazirla() { HazirlaEylem?.Invoke(); return HazirlikSatirlari; }
        public Profil ProfilBul(Action<string> log) => ProfilSec != null ? ProfilSec() : Profil;
        public bool ManifestHatasi;
        public Manifest ManifestOku() => ManifestHatasi ? throw new IOException("manifest") : Manifest.Oku();
        public ISistem SistemOlustur(Manifest manifest, Profil profil) { Sistem.Hedef = profil; return Sistem; }
        public (IOnarim Islem, Func<bool> YenidenBaslat) OnarimOlustur(
            Profil profil, Manifest manifest, Func<string, bool> sor,
            Action<string> log, CancellationToken iptal, bool etkilesimli) => (Onarim, () => Onarim.YenidenBaslat);
        public void DosyayaEkle(string yol, string satir)
        {
            DosyaYaz?.Invoke(yol, satir);
            Yazilanlar.Add((yol, satir));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CalismaDiziniHazirlamaHatasiYolaGore(bool yazan)
    {
        var ortam = new SahteOrtam { HazirlaEylem = () => throw new UnauthorizedAccessException("ACL") };
        var uyarilar = new List<string>();
        var oturum = new Oturum(ortam);
        if (yazan)
        {
            var hata = Assert.Throws<InvalidOperationException>(() => oturum.CalismaDiziniHazirla(true, true, uyarilar.Add));
            Assert.Contains("işlem yapılmadı", hata.Message);
            Assert.Null(oturum.LogYolu);
            Assert.Empty(uyarilar);
        }
        else
        {
            Assert.False(oturum.CalismaDiziniHazirla(false, true, uyarilar.Add));
            Assert.Null(oturum.LogYolu);
            Assert.Contains("ACL", Assert.Single(uyarilar));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DestekHazirligiYeniLogAcmaz(bool oncekiLogVar)
    {
        var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        if (oncekiLogVar)
        {
            Assert.True(oturum.CalismaDiziniHazirla(yazan: true));
            Assert.NotNull(oturum.LogYolu);
        }
        var onceki = oturum.LogYolu;
        Assert.True(oturum.CalismaDiziniHazirla(yazan: true, yeniLogDosyasi: false));
        Assert.Equal(onceki, oturum.LogYolu);
        oturum.Kaydet("destek");
        if (oncekiLogVar) Assert.Equal(onceki, Assert.Single(ortam.Yazilanlar).Yol);
        else Assert.Empty(ortam.Yazilanlar);
    }

    [Fact]
    public void DestekAcilirkenLogDiziniHatasiIslemiEngeller()
    {
        var ortam = new SahteOrtam { HazirlaEylem = () => throw new IOException("logs") };
        var oturum = new Oturum(ortam);
        var hata = Assert.Throws<InvalidOperationException>(() =>
            oturum.CalismaDiziniHazirla(yazan: true, yeniLogDosyasi: false));
        Assert.Contains("logs", hata.Message);
        Assert.Null(oturum.LogYolu);
    }

    [Fact]
    public void YazanHazirlikYeniLogAcarVeHazirlikSatirlariniYazar()
    {
        var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        Assert.True(oturum.CalismaDiziniHazirla(yazan: true));
        var ilkYol = oturum.LogYolu;
        Assert.NotNull(ilkYol);
        ortam.HazirlikSatirlari.AddRange(new[] { "Dizin hazır", "İzinler hazır" });
        Assert.True(oturum.CalismaDiziniHazirla(yazan: true));
        Assert.NotNull(oturum.LogYolu);
        Assert.NotEqual(ilkYol, oturum.LogYolu);
        Assert.All(ortam.Yazilanlar, kayit => Assert.Equal(oturum.LogYolu, kayit.Yol));
        Assert.Equal(ortam.HazirlikSatirlari, ortam.Yazilanlar.Select(k => k.Satir.Substring(20).TrimEnd()));
        Assert.Equal(oturum.LogMetni, string.Concat(ortam.Yazilanlar.Select(k => k.Satir)));
    }

    [Fact]
    public void CalismaDiziniIptaliYutulmaz()
    {
        var ortam = new SahteOrtam { HazirlaEylem = () => throw new OperationCanceledException() };
        var oturum = new Oturum(ortam);
        Assert.Throws<OperationCanceledException>(() => oturum.CalismaDiziniHazirla(false));
    }

    [Fact]
    public void DosyaYazimHatasindaLogYoluKapanirBellekSurer()
    {
        var ortam = new SahteOrtam { DosyaYaz = (_, _) => throw new IOException("disk dolu") };
        var logHatalari = new List<string>();
        var oturum = new Oturum(ortam, logHatasi: logHatalari.Add);
        Assert.True(oturum.CalismaDiziniHazirla(false));
        Assert.NotNull(oturum.LogYolu);
        oturum.Kaydet("ilk");
        Assert.Null(oturum.LogYolu);
        Assert.Single(logHatalari);
        oturum.Kaydet("ikinci");
        Assert.Contains("ilk", oturum.LogMetni);
        Assert.Contains("ikinci", oturum.LogMetni);
        Assert.Single(logHatalari);
    }

    [Fact]
    public void TaraYoneticiProfiliVeTekKontrolHatasiniRaporlar()
    {
        var ortam = new SahteOrtam
        {
            Profil = new Profil("admin", "S-1-5-21-9", "/admin", yoneticiyeDonuldu: true),
            Sistem = { IdeHata = true }
        };
        var oturum = new Oturum(ortam);
        var sonuc = oturum.Tara();
        Assert.Contains(sonuc.Satirlar, s => s.Ad == "Profil" && s.Sonuc.Durum == Durum.Uyari && !s.Onarilabilir);
        Assert.Contains(sonuc.Satirlar, s => s.Ad == "Arduino IDE" && s.Sonuc.Durum == Durum.Uyari && s.Sonuc.Mesaj.Contains("Okunamadı"));
        Assert.Equal(7, sonuc.Satirlar.Count);
    }

    [Fact]
    public void TopluOnarimAtlananPortuBilgiOlarakYazarVeAraTeshisiOzetlemez()
    {
        var ortam = new SahteOrtam();
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        ortam.Onarim.OnarimSonrasi = ad =>
        {
            if (ad == "CP210x" || ad == "CH340") ortam.Sistem.KuruluSuruculer.Add(ad);
        };
        var canli = new CanliGunluk(Manifest.Oku());
        var oturum = new Oturum(ortam, canli.Ekle);
        oturum.Tara(ozetle: false);
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, etkilesimli: false, CancellationToken.None);

        Assert.False(sonuc.HataVar);
        Assert.Equal(new[] { "CP210x", "CH340" }, ortam.Onarim.Calisan);
        var ozet = canli.YeniOzet();
        Assert.Contains("– COM portu atlandı: kart takılı değil", ozet);
        Assert.DoesNotContain("✕ COM portu", ozet);
        Assert.DoesNotContain("✕ CH340", ozet);
        Assert.Contains("✓ CP210x hazır", ozet);
        Assert.Contains("✓ CH340 hazır", ozet);
        // Ara yeniden teşhis ham logda tam olarak korunur.
        Assert.Contains("CH340 | Hata | Sürücü bulunamadı.", canli.ToString());
    }

    [Fact]
    public void TopluOnarimHatadanSonraKartaGecerVeTekliHedefEskiSurucuyuOnarir()
    {
        var ortam = new SahteOrtam();
        ortam.Sistem.KuruluSuruculer.Add("CP210x");
        ortam.Sistem.SurucuEski = new[] { "CH340" };
        ortam.Sistem.IdeSurum = Array.Empty<string>();
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Onarim.HataAt = ad => ad == "arduino-ide";
        ortam.Onarim.OnarimSonrasi = ad =>
        {
            if (ad == "arduino:avr") ortam.Sistem.KuruluPaketler.Add(ad);
            if (ad == "CH340") ortam.Sistem.KuruluSuruculer.Add(ad);
        };

        var oturum = new Oturum(ortam);
        oturum.Tara();
        var toplu = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.True(toplu.HataVar);
        Assert.Equal(new[] { "arduino-ide", "arduino:avr" }, ortam.Onarim.Calisan);

        ortam.Onarim.Calisan.Clear();
        var tekli = oturum.Onar(OnarimHedefi.Tek("CH340"), _ => true, false, CancellationToken.None);
        Assert.False(tekli.HataVar);
        Assert.Equal(new[] { "CH340" }, ortam.Onarim.Calisan);
    }

    private static Port MesgulPort() =>
        new Port { Kimlik = @"USB\VID_2341&PID_0043", Kod = 0, Ad = "COM4", Sahip = "terminal (42)" };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TopluOnarimPortVeIdeHatasindanSonraKartaGecer(bool yok)
    {
        var ortam = new SahteOrtam();
        ortam.Sistem.KuruluSuruculer.UnionWith(new[] { "CP210x", "CH340" });
        if (!yok) ortam.Sistem.Aygitlar = new[] { MesgulPort() };
        ortam.Sistem.IdeSurum = Array.Empty<string>();
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        ortam.Onarim.HataAt = ad => ad == "port" || ad == "arduino-ide";
        var oturum = new Oturum(ortam);
        oturum.Tara();
        int yenileme = 0;
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None,
            teshisGuncellendi: _ => yenileme++);
        Assert.True(sonuc.HataVar);
        Assert.Equal(yok ? 1 : 2, sonuc.Bildirimler.Count);
        Assert.Equal(yok ? new[] { "arduino-ide", "deneyap:esp32" }
            : new[] { "port", "arduino-ide", "deneyap:esp32" }, ortam.Onarim.Calisan);
        Assert.Equal(yok ? 2 : 3, yenileme);
    }

    [Theory]
    [InlineData("port")]
    [InlineData("arduino-ide")]
    public void TekliHedefGorunenAdYerineKimlikleSecilir(string hedef)
    {
        var ortam = new SahteOrtam();
        new Oturum(ortam).Onar(OnarimHedefi.Tek(hedef), _ => true, false, CancellationToken.None);
        Assert.Equal(hedef, Assert.Single(ortam.Onarim.Calisan));
    }

    [Fact]
    public void SurucudenSonraHatayaDusenPortBirKezOnarilir()
    {
        var ortam = new SahteOrtam();
        ortam.Sistem.KuruluSuruculer.Add("CH340");
        ortam.Sistem.KuruluPaketler.UnionWith(new[] { "deneyap:esp32", "arduino:avr" });
        ortam.Onarim.OnarimSonrasi = _ => ortam.Sistem.Aygitlar = new[] { MesgulPort() };
        var oturum = new Oturum(ortam);
        oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.Equal(new[] { "CP210x", "port" }, ortam.Onarim.Calisan);
        Assert.DoesNotContain("Port onarımı atlandı", oturum.LogMetni);
    }

    [Fact]
    public void AdimArasindaIptalSonTeshisiHamLoguCogaltmadanOzetler()
    {
        using var iptal = new CancellationTokenSource();
        var ortam = new SahteOrtam();
        ortam.Onarim.OnarimSonrasi = ad => ortam.Sistem.KuruluSuruculer.Add(ad);
        var gunluk = new CanliGunluk();
        var oturum = new Oturum(ortam, gunluk.Ekle);
        oturum.Tara(ozetle: false);
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, true, iptal.Token,
            teshisGuncellendi: _ =>
            {
                ortam.Zaman = ortam.Zaman.AddMinutes(1);
                iptal.Cancel();
            });
        Assert.True(sonuc.Durduruldu);
        Assert.Equal("CP210x", Assert.Single(ortam.Onarim.Calisan));
        Assert.Contains("10:00  ✓ CP210x hazır", gunluk.YeniOzet());
        Assert.Equal(oturum.LogMetni, gunluk.ToString());
        Assert.Single(oturum.LogMetni.Split('\n'), s => s.Contains("CP210x | Tamam"));
    }

    [Fact]
    public void SidDegisimiVeYenidenBaslatmaDonguyuDurdurur()
    {
        var ortam = new SahteOrtam();
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        ortam.Onarim.OnarimSonrasi = ad =>
        {
            ortam.Sistem.KuruluSuruculer.Add(ad);
            ortam.Onarim.YenidenBaslat = true;
        };
        var oturum = new Oturum(ortam);
        oturum.Tara();
        var r1 = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.True(r1.YenidenBaslat);
        Assert.Equal(new[] { "CP210x" }, ortam.Onarim.Calisan);
        Assert.Contains("Bilgisayarı yeniden başlatın.", r1.Bildirimler);

        // SID değişimi testi
        var ortam2 = new SahteOrtam();
        ortam2.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam2.Sistem.KuruluPaketler.Add("arduino:avr");
        int profilCagrisi = 0;
        ortam2.ProfilSec = () => ++profilCagrisi == 1
            ? new Profil("ogrenci1", "S-1", "/p1")
            : new Profil("ogrenci2", "S-2", "/p2");
        var oturum2 = new Oturum(ortam2);
        oturum2.Tara();
        var r2 = oturum2.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.True(r2.HataVar);
        Assert.Empty(ortam2.Onarim.Calisan);
        Assert.Contains(r2.Bildirimler, b => b.Contains("Konsol kullanıcısı değişti"));
    }

    [Theory]
    [InlineData(true, "Manifest okunamadı; onarım durduruldu.")]
    [InlineData(false, "Konsol kullanıcısı değişti.")]
    public void AdimSonrasiProfilVeyaManifestKaybiHataBildirir(bool manifest, string beklenen)
    {
        var ortam = new SahteOrtam();
        ortam.Onarim.OnarimSonrasi = _ =>
        {
            if (manifest) ortam.ManifestHatasi = true;
            else ortam.Profil = new Profil("yeni", "S-2", "/yeni");
        };
        var mesajlar = new List<string>();
        var gunluk = new CanliGunluk();
        var sonuc = new Oturum(ortam, gunluk.Ekle).Onar(OnarimHedefi.Tumu(), _ => true, false,
            CancellationToken.None, mesaj: mesajlar.Add);
        Assert.True(sonuc.HataVar);
        Assert.Equal("CP210x", Assert.Single(ortam.Onarim.Calisan));
        Assert.Equal(beklenen, Assert.Single(sonuc.Bildirimler));
        Assert.Contains(beklenen, mesajlar);
        Assert.Contains("✕ " + beklenen, gunluk.YeniOzet());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void KonsolIptaldeYalnizHataDondurur(bool json, bool sid)
    {
        var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        oturum.Tara();
        if (sid) ortam.Profil = new Profil("yeni", "S-2", "/yeni");
        else ortam.Onarim.OnarimSonrasi = _ => throw new OperationCanceledException("İptal edildi.");
        var secim = Secenekler.Oku(new[] { "--onar", "CP210x" });
        // Ayrıştırıcı --onar --json kabul etmez. Ortak JSON hata yolunu ayrıca sına.
        secim.Json = json;
        var cikti = new List<string>();
        Assert.Equal(1, Konsol.TeshisSonucunuYaz(secim, oturum, cikti.Add));
        var mesaj = sid ? "Hedef profil değişti." : "İptal edildi.";
        Assert.DoesNotContain(cikti, s => s.Contains(" | "));
        if (sid) Assert.Empty(ortam.Onarim.Calisan);
        if (json)
        {
            using var belge = System.Text.Json.JsonDocument.Parse(cikti.Last());
            var hata = Assert.Single(belge.RootElement.EnumerateArray());
            Assert.Equal("hata", hata.GetProperty("id").GetString());
            Assert.Equal(mesaj, hata.GetProperty("mesaj").GetString());
        }
        else Assert.Equal("Hata: " + mesaj, cikti.Last());
    }

    [Fact]
    public void KonsolYenidenBaslatmaUyarisiVerir()
    {
        var ortam = new SahteOrtam();
        ortam.Onarim.YenidenBaslat = true;
        var oturum = new Oturum(ortam);
        oturum.Tara();
        var cikti = new List<string>();
        Assert.Equal(1, Konsol.TeshisSonucunuYaz(Secenekler.Oku(new[] { "--onar", "hepsi" }), oturum, cikti.Add));
        Assert.Contains("Yeniden başlatma gerekli.", cikti);
    }

    [Fact]
    public void IptalDurumundaOnarimDurdurulur()
    {
        var ortam = new SahteOrtam();
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        using var cts = new CancellationTokenSource();
        ortam.Onarim.OnarimSonrasi = _ => cts.Cancel();
        var oturum = new Oturum(ortam);
        oturum.Tara();
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, cts.Token);
        Assert.True(sonuc.Durduruldu);
        Assert.Equal(new[] { "CP210x" }, ortam.Onarim.Calisan);
        Assert.Contains("Onarım durduruldu.", sonuc.Bildirimler);
    }

    [Theory]
    [InlineData("--teshis", true, false)]
    [InlineData("--teshis --json", true, false)]
    [InlineData("--onar arduino:avr --zorla", true, true)]
    [InlineData("--onar CH340", true, true)]
    [InlineData("--onar hepsi --zorla", true, true)]
    [InlineData("--onar hepsi", true, true)]
    [InlineData("--onar port", true, true)]
    [InlineData("--uzak-destek ac", true, true)]
    [InlineData("--uzak-destek kapat", true, false)]
    [InlineData("--uzak-destek durum", true, false)]
    [InlineData("--bildir", true, false)]
    [InlineData("--bildir --json", false, false)]
    [InlineData("--uzak-destek", false, false)]
    [InlineData("--uzak-destek ac --zorla", false, false)]
    [InlineData("--teshis --zorla", false, false)]
    [InlineData("--onar foo", false, false)]
    [InlineData("--onar", false, false)]
    [InlineData("--onar hepsi --json", false, false)]
    public void SeceneklerKomutVeYazanPolitikasi(string arg, bool gecerli, bool yazan)
    {
        var secim = Secenekler.Oku(arg.Split(' '));
        Assert.Equal(gecerli, secim != null);
        Assert.Equal(gecerli ? 0 : 2, Secenekler.Cikis(secim, new[] { Durum.Tamam }));
        if (gecerli)
        {
            Assert.Equal(yazan, secim.Yazan);
            Assert.Equal(arg.Contains("--zorla"), secim.Zorla);
            Assert.Equal(arg.Contains("--json"), secim.Json);
            Assert.Equal(1, Secenekler.Cikis(secim, new[] { Durum.Tamam, Durum.Uyari }));
            Assert.Equal(1, Secenekler.Cikis(secim, new[] { Durum.Hata }));
            if (secim.Islem == "--onar")
            {
                var hedef = secim.HedefSec();
                Assert.Equal(secim.Hedef == "hepsi", hedef.Hepsi);
                if (!hedef.Hepsi) Assert.Equal(secim.Hedef, hedef.TekKimlik);
            }
        }
    }
}
