using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using KartOnar;
using Xunit;

public class DestekTests
{
    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "/i")]
    [InlineData(2, "/i /fa")]
    [InlineData(4, "/i /fa /x /i")]
    public void HizmetGorulunceMsiAdimlariDurur(int hazir, string beklenen)
    {
        var komutlar = new System.Collections.Generic.List<string>();
        var sorgular = new System.Collections.Generic.List<int>();
        var yenidenBaslat = UzakDestek.SshdKur(() =>
        {
            sorgular.Add(komutlar.Count);
            return komutlar.Count == hazir;
        }, kip =>
        {
            komutlar.Add(kip);
            return 0;
        });
        Assert.False(yenidenBaslat);
        Assert.Equal(beklenen, string.Join(" ", komutlar));
        Assert.Equal(hazir, sorgular[sorgular.Count - 1]);
        Assert.Single(sorgular, adim => adim == hazir);
        Assert.DoesNotContain(3, sorgular);
    }

    [Theory]
    [InlineData(1603, 1603, 1603, 0, false)]
    [InlineData(0, 3010, 1605, 0, true)]
    [InlineData(0, 1603, 3010, 0, true)]
    [InlineData(0, 1641, 1605, 0, true)]
    [InlineData(0, 1603, 1605, 1641, true)]
    public void AraMsiHatalarindanSonraSonKurulumuDener(int ilk, int onar, int kaldir, int son, bool beklenenYenidenBaslat)
    {
        var kodlar = new[] { ilk, onar, kaldir, son };
        var kipler = new System.Collections.Generic.List<string>();
        var yenidenBaslat = UzakDestek.SshdKur(() => kipler.Count == 4, kip =>
        {
            kipler.Add(kip);
            return kodlar[kipler.Count - 1];
        });
        Assert.Equal(beklenenYenidenBaslat, yenidenBaslat);
        Assert.Equal("/i /fa /x /i", string.Join(" ", kipler));
    }

    [Theory]
    [InlineData(1, 3010)]
    [InlineData(1, 1641)]
    [InlineData(2, 3010)]
    [InlineData(2, 1641)]
    public void HizmetGeldigindeYenidenBaslatmaDoner(int hazir, int kod)
    {
        int adet = 0;
        var yenidenBaslat = UzakDestek.SshdKur(() => adet == hazir, kip => ++adet == hazir ? kod : 0);
        Assert.True(yenidenBaslat);
        Assert.Equal(hazir, adet);
    }

    [Theory]
    [InlineData(1, 1618)]
    [InlineData(2, 1618)]
    [InlineData(3, 1618)]
    [InlineData(4, 1603)]
    public void MesgulMsiVeyaSonKurulumHatasiDurdurur(int adim, int kod)
    {
        int adet = 0;
        var hata = Assert.Throws<InvalidOperationException>(() =>
            UzakDestek.SshdKur(() => adet == 4, kip => ++adet == adim ? kod : 0));
        Assert.Equal(adim, adet);
        Assert.Equal(kod == 1618 ? KomutPolitikasi.MsiMesgul : "OpenSSH kurulumu başarısız. Çıkış kodu 1603", hata.Message);
    }

    [Fact]
    public void OnarimSonundaHizmetYoksaHataVerir()
    {
        int adet = 0;
        var hata = Assert.Throws<InvalidOperationException>(() =>
            UzakDestek.SshdKur(() => false, kip => { adet++; return 0; }));
        Assert.Equal(4, adet);
        Assert.Contains("sshd", hata.Message);
    }

    [Theory]
    [InlineData(3010)]
    [InlineData(1641)]
    public void YenidenBaslatmaBeklerkenTekrarKurmaz(int kod)
    {
        int adet = 0;
        var hata = Assert.Throws<InvalidOperationException>(() =>
            UzakDestek.SshdKur(() => false, kip => { adet++; return kod; }));
        Assert.Equal(1, adet);
        Assert.Equal(UzakDestek.BekleyenKurulum, hata.Message);
    }

    [Theory]
    [InlineData("Installed", 1072, true)]
    [InlineData("InstallPending", 0, true)]
    [InlineData("UninstallPending", 1060, true)]
    [InlineData("Installed", 0, false)]
    [InlineData("NotPresent", 1060, false)]
    public void BekleyenOpenSsh(string durum, int kod, bool bekliyor) =>
        Assert.Equal(bekliyor, UzakDestek.Bekliyor(durum, kod));

    [Theory]
    [InlineData("S-1-5-11", 0x200A9, true)]
    [InlineData("S-1-5-11", 0x116, false)]
    [InlineData("S-1-5-32-545", 0x10000, false)]
    [InlineData("S-1-1-0", 0x40, false)]
    [InlineData("S-1-3-0", 0x80000, false)]
    [InlineData("S-1-3-0", 0x40000, false)]
    public void PilotDizinIzinleri(string kim, int izin, bool uygun)
    {
        var acl = UzakDestek.Acl;
        var yazanlar = new System.Collections.Generic.List<string>();
        foreach (var sid in new[] { UzakDestek.Yoneticiler, UzakDestek.Sistem, kim })
            if (acl.Degistirebilir(sid == kim ? izin : 0x1F01FF)) yazanlar.Add(sid);
        Assert.Equal(uygun, acl.Guvenilir(UzakDestek.Yoneticiler, yazanlar));
    }

    [Theory]
    [InlineData("Match Group administrators\r\n AuthorizedKeysFile __PROGRAMDATA__/ssh/administrators_authorized_keys")]
    [InlineData("#PasswordAuthentication yes\nPasswordAuthentication yes\nMatch all\n passwordauthentication=yes\n")]
    [InlineData("  MATCH Group administrators\n PubkeyAuthentication no\n")]
    [InlineData("")]
    public void AnahtarZorunluVeTekrarEdilebilir(string girdi)
    {
        var ayar = UzakDestek.Ayarla(girdi, "yöneticiler");
        Assert.StartsWith("PasswordAuthentication no\r\n", ayar);
        Assert.Contains("AuthenticationMethods publickey", ayar);
        Assert.Contains("AllowGroups administrators \"yöneticiler\"", ayar);
        Assert.DoesNotContain("\nPasswordAuthentication yes", ayar);
        Assert.DoesNotContain("passwordauthentication=yes", ayar);
        Assert.Equal(ayar, UzakDestek.Ayarla(ayar, "yöneticiler"));
    }

    [Theory]
    [InlineData("ListenAddress 0.0.0.0:2222")]
    [InlineData("Include *.conf")]
    [InlineData("Port 2222")]
    [InlineData("TrustedUserCAKeys custom")]
    [InlineData("AllowGroups staff")]
    public void OzelSshAyari(string satir) => Assert.Throws<InvalidDataException>(() => UzakDestek.Ayarla(satir));

    [Fact]
    public void AclYalnizIkiSid()
    {
        Assert.False(UzakDestek.Acl.Miras);
        Assert.Equal(new[] { "S-1-5-32-544", "S-1-5-18" }, UzakDestek.Acl.TamYetkili);
    }

    [Fact]
    public void GeceYarisiVeYenileme()
    {
        var ilk = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.FromHours(3));
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 1, 30, 0, ilk.Offset), UzakDestek.Bitis(ilk));
        Assert.Equal(ilk.AddHours(3), UzakDestek.Bitis(ilk.AddHours(1)));
    }

    [Theory]
    [InlineData("127.1.2.3", false)]
    [InlineData("169.254.0.1", false)]
    [InlineData("169.253.0.1", true)]
    [InlineData("0.0.0.0", false)]
    [InlineData("fe80::1", false)]
    [InlineData("192.168.1.10", true)]
    [InlineData("10.1.2.3", true)]
    public void Ip(string adres, bool beklenen) => Assert.Equal(beklenen, UzakDestek.Yerel(IPAddress.Parse(adres)));

    [Theory]
    [InlineData("S-1-5-18", "S-1-5-32-544", true)]
    [InlineData("S-1-5-32-544", "S-1-5-18", true)]
    [InlineData("S-1-5-21-42", "S-1-5-18", false)]
    [InlineData("S-1-5-18", "S-1-5-11", false)]
    public void SshSahipVeYazmaIzni(string sahip, string yazan, bool uygun) =>
        Assert.Equal(uygun, UzakDestek.Acl.Guvenilir(sahip, new[] { yazan }));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void YenidenDeneYalnizTuneliBaslatir(bool hata)
    {
        var ortam = new SahteSsh { TunelHatasi = true };
        var destek = new UzakDestek(ortam, _ => { });
        destek.Ac();
        var simdi = DateTime.Now;
        ortam.Anlik.HizmetAcik = true;
        ortam.Anlik.Bitis = simdi.AddMinutes(42);
        ortam.Anlik.Ipler = new[] { IPAddress.Parse("192.168.1.23") };
        var yerel = destek.DurumOku();
        Assert.True(yerel.TunelDenenebilir(simdi));
        Assert.Equal("Kalan süre 00:42:00", yerel.KalanSure(simdi));
        Assert.Contains("IPv4 192.168.1.23", yerel.Ag);
        var sira = ortam.Sira.ToArray();
        var gorevler = ortam.Gorevler.ToArray();
        ortam.TunelHatasi = hata;
        ortam.Protokol = null;
        using var oturum = new UzakDestekOturumu(_ => ortam, _ => { },
            Array.Empty<TcpConnectionInformation>, null, null, null, akis: Akis(ortam));
        oturum.TuneliYenidenDene();
        Assert.Equal("auto", ortam.Protokol);
        Assert.Equal(sira, ortam.Sira);
        Assert.Equal(gorevler, ortam.Gorevler);
        var sonuc = destek.DurumOku();
        Assert.Equal(yerel.Bitis, sonuc.Bitis);
        Assert.True(sonuc.Acik);
        Assert.Equal(hata, sonuc.TunelDenenebilir(simdi));
        Assert.Equal(hata ? null : "https://bir-iki.trycloudflare.com", sonuc.TunelAdresi);
    }

    [Theory]
    [InlineData(false, 10, true, null)]
    [InlineData(true, 0, true, null)]
    [InlineData(true, null, true, null)]
    [InlineData(true, 10, false, null)]
    [InlineData(true, 10, true, "https://acik.trycloudflare.com")]
    public void YenidenDeneGuncelDurumuDogrulamadanIslemYapmaz(bool acik, int? dakika, bool denenmis, string adres)
    {
        var simdi = DateTimeOffset.Now;
        var ortam = new SahteSsh();
        ortam.Anlik.HizmetAcik = acik;
        ortam.Anlik.Bitis = dakika.HasValue ? simdi.LocalDateTime.AddMinutes(dakika.Value) : null;
        ortam.Anlik.TunelDenenmis = denenmis;
        ortam.Anlik.TunelAdresi = adres;
        var destek = new UzakDestek(ortam, _ => { }, () => simdi);
        Assert.False(destek.DurumOku().TunelDenenebilir(simdi.LocalDateTime));
        Assert.Throws<InvalidOperationException>(destek.TuneliYenidenDene);
        Assert.Empty(ortam.Sira);
        Assert.Equal(0, ortam.DurdurmaSayisi);
        Assert.Null(ortam.Protokol);
        Assert.Equal(adres, ortam.Anlik.TunelAdresi);
    }

    [Fact]
    public void TunelHatasiYerelSshyiKapatmaz()
    {
        var ortam = new SahteSsh { TunelHatasi = true };
        var log = new List<string>();
        var destek = new UzakDestek(ortam, log.Add);
        destek.Ac("http2");
        Assert.Equal("http2", ortam.Protokol);
        Assert.Equal("doğrula", ortam.Sira[^1]);
        Assert.Equal(2, ortam.DurdurmaSayisi);
        Assert.Empty(ortam.Anlik.TunelAdresi);
        Assert.DoesNotContain("kapat", ortam.Sira);
        Assert.Contains(log, satir => satir.Contains("Tünel açılamadı"));
    }

    [Fact]
    public void AcikTuneliKesmedenIkiKapanisGoreviniYeniler()
    {
        var ortam = new SahteSsh();
        var destek = new UzakDestek(ortam, _ => { });
        destek.Ac();
        Assert.Equal("auto", ortam.Protokol);
        ortam.Anlik.HizmetAcik = true;
        ortam.Anlik.Bitis = DateTime.Now.AddMinutes(10);
        Assert.Contains(ortam.Anlik.TunelAdresi, destek.DurumOku().Metin(DateTime.Now));
        ortam.Sira.Clear();
        ortam.Gorevler.Clear();
        destek.Ac("http2");
        Assert.Equal("auto", ortam.Protokol);
        Assert.Equal(1, ortam.DurdurmaSayisi);
        Assert.Equal("betik görev", string.Join(" ", ortam.Sira));
        Assert.Single(ortam.Gorevler);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    [InlineData(null, 1)] // Okunamadı veya kapatma sürüyor.
    public void EskiTunelBetigiYalnizKesinYokkenAtlanir(bool? iz, int beklenen)
    {
        var ortam = new SahteSsh { TunelIzi = () => iz ?? throw new TimeoutException("sürüyor") };
        new UzakDestek(ortam, _ => { }).Ac();
        Assert.Equal(beklenen, ortam.DurdurmaSayisi);
        // Betik her açılışta, tünelle veya denemeyle, bir kez çalışır.
        Assert.Equal(1 - beklenen, ortam.DenemeSayisi);
        Assert.Equal("doğrula", ortam.Sira[^1]);
    }

    [Fact]
    public void KapatmaBetigiCalisamiyorsaDestekAcilmaz()
    {
        var ortam = new SahteSsh { TunelIzi = () => false, BetikEngelli = true, KapatmaHatasi = true };
        var hata = Assert.Throws<InvalidOperationException>(new UzakDestek(ortam, _ => { }).Ac);
        Assert.Contains("betik çalıştırma devre dışı", hata.Message);
        // Güvenlik duvarına ve sshd'ye hiç dokunulmaz; yalnız acil kapatma denenir.
        Assert.Equal("betik betik kapat", string.Join(" ", ortam.Sira));
        Assert.Null(ortam.Protokol);
    }

    [Theory]
    [InlineData("InstallPending", 0, false)]
    [InlineData("Installed", 1072, false)] // Sorgudan sonra hizmet silinmeye başladı.
    [InlineData("Installed", 0, true)]
    public void OnaySirasindakiSorguKullanilirHizmetYenidenOkunur(string durum, int hizmetKodu, bool acilir)
    {
        var ortam = new SahteSsh { Bilesen = durum, HizmetKodu = 0 };
        var log = new List<string>();
        using var oturum = new UzakDestekOturumu(yaz => { yaz?.Invoke("sorgu satırı"); return ortam; }, log.Add,
            Array.Empty<TcpConnectionInformation>, null, null, null);
        var sorgu = oturum.BilesenSorgula();
        sorgu.Bekle();
        Assert.Empty(log);
        Assert.Empty(ortam.Sira);
        // Yalnız onay sırasında okunan değer kullanılır.
        ortam.Bilesen = "ikinci kez sorulmamalı";
        ortam.HizmetKodu = hizmetKodu;
        var akis = Akis(ortam, log);
        if (acilir) akis.Yurut(DestekIslemi.Ac, bilesen: sorgu);
        else Assert.Contains(UzakDestek.BekleyenKurulum,
            Assert.Throws<InvalidOperationException>(() => akis.Yurut(DestekIslemi.Ac, bilesen: sorgu)).Message);
        Assert.Contains("OpenSSH.Server • " + durum, log);
        Assert.Equal(acilir, ortam.Sira.Contains("engel"));
    }

    [Fact]
    public async Task VazgecilenSorguYeniOnayinSorgusuylaCakismaz()
    {
        using var birak = new ManualResetEventSlim();
        var log = new List<string>();
        var sira = 0;
        using var oturum = new UzakDestekOturumu(yaz =>
        {
            var no = Interlocked.Increment(ref sira);
            yaz("sorgu " + no);
            if (no > 1) return new SahteSsh { Bilesen = "yeni" };
            if (!birak.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            throw new IOException("eski sorgunun hatası");
        }, log.Add, Array.Empty<TcpConnectionInformation>, null, null, null);
        oturum.BilesenSorgula();
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref sira) == 1, 5000));
        var yeni = oturum.BilesenSorgula();
        await Task.Delay(200);
        Assert.Equal(1, Volatile.Read(ref sira));
        birak.Set();
        Assert.Equal("yeni", yeni.Sonuc());
        Assert.Equal("sorgu 2", Assert.Single(log));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SureYenilenemezseDestekKapatilirVeIlkHataBildirilir(bool kapatmaHatasi)
    {
        var ortam = new SahteSsh();
        var log = new List<string>();
        var destek = new UzakDestek(ortam, log.Add);
        destek.Ac();
        ortam.Anlik.HizmetAcik = true;
        ortam.Anlik.Bitis = DateTime.Now.AddMinutes(10);
        ortam.Sira.Clear();
        ortam.GorevHatasi = true;
        ortam.KapatmaHatasi = kapatmaHatasi;
        var hata = Assert.Throws<InvalidOperationException>(destek.Ac);
        Assert.Contains("hizmet kurulamadı", hata.Message);
        Assert.Equal("betik görev betik kapat", string.Join(" ", ortam.Sira));
        Assert.Equal(kapatmaHatasi, log.Exists(s => s.StartsWith(GunlukSatiri.KapatmaHatasi(""))));
    }

    [Fact]
    public void GorevdekiYedekPayiGercekBitiseEklenmez()
    {
        var bitis = new DateTimeOffset(2026, 12, 22, 20, 0, 0, TimeSpan.Zero);
        var gorev = XDocument.Parse(WindowsSshOrtami.KapanisGoreviXml(@"C:\a & b\kapat.ps1", bitis));
        string Deger(string ad) => gorev.Descendants().Single(e => e.Name.LocalName == ad).Value;
        var aciklama = Deger("Description");
        var tetik = bitis.LocalDateTime.AddMinutes(2);
        Assert.Equal(tetik, DateTimeOffset.Parse(Deger("StartBoundary"), CultureInfo.InvariantCulture).LocalDateTime);
        Assert.EndsWith(@"-File ""C:\a & b\kapat.ps1""", Deger("Arguments"));
        var acilis = WindowsSshOrtami.KapanisGoreviXml("kapat.ps1", null);
        Assert.Contains("<BootTrigger />", acilis);
        Assert.DoesNotContain("Description", acilis);
        Assert.Equal(bitis.LocalDateTime, new SureGorevi(aciklama, tetik).Bitis);
        // Eski sürümün ve pilotun görevinde açıklama yoktur; tetikleme anı bitiştir.
        Assert.Equal(tetik, new SureGorevi(null, tetik).Bitis);
        Assert.Equal(tetik, new SureGorevi("", tetik).Bitis);
    }

    [Theory]
    [InlineData(0, 120)]
    [InlineData(-300, -180)] // Saat beş saat geri alındı; sayaç iki saatin dolduğu anı korur.
    [InlineData(60, 120)] // Saat ileri alındı; duvar saati önce dolar.
    public void SaatGeriAlinincaDestekUzamaz(int saatFarki, int beklenen)
    {
        var acilis = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        var bitis = acilis.AddHours(2);
        const long acilisTik = 1000000;
        Assert.Equal(acilis.AddMinutes(beklenen).ToLocalTime(), DestekSuresi.YerelBitis(
            new BitisKaydi(bitis.Ticks, acilisTik + 7200000), acilis.AddMinutes(saatFarki), acilisTik));
    }

    [Fact]
    public async Task SurenKapatmaBeklenirBitmezseHataVerilir()
    {
        var yol = Path.GetTempFileName();
        try
        {
            var kilit = new FileStream(yol, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.Throws<TimeoutException>(() => KapatmaKilidi.Bekle(yol, TimeSpan.FromMilliseconds(300)));
            var bekleyen = Task.Run(() => KapatmaKilidi.Bekle(yol, TimeSpan.FromSeconds(10)));
            await Task.Delay(300);
            Assert.False(bekleyen.IsCompleted);
            kilit.Dispose();
            await bekleyen.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { File.Delete(yol); }
    }

    private sealed class Baglanti : TcpConnectionInformation
    {
        public override IPEndPoint LocalEndPoint => new(IPAddress.Any, 22);
        public override IPEndPoint RemoteEndPoint => new(IPAddress.Loopback, 1234);
        public override TcpState State => TcpState.Established;
    }

    private sealed class KodSunucusu : ILogAktarici
    {
        public string KokAdres => "https://ornek.test";
        public int Istek;
        public readonly TaskCompletionSource Basladi = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly ManualResetEventSlim Yanitla = new();

        public string Gonder(byte[] json)
        {
            Interlocked.Increment(ref Istek);
            var eski = LogGonderimi.Oku<LogPaketi>(json).log.StartsWith("TUNEL https://eski.");
            if (eski)
            {
                Basladi.SetResult();
                if (!Yanitla.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
            }
            var kod = eski ? "ABCD23" : "K7M2QX";
            return $$"""{"kod":"{{kod}}","url":"https://ornek.test/log/{{kod}}","silinme":"2027-01-01T00:00:00Z"}""";
        }
    }

    [Fact]
    public async Task SureDolarkenSurenYoklamaKapatmaDogrulamasiniGeriAlamaz()
    {
        var simdi = new DateTime(2026, 1, 1);
        var bitis = simdi.AddSeconds(17);
        var acik = new SahteSsh();
        acik.Anlik.HizmetAcik = true;
        acik.Anlik.Bitis = bitis;
        acik.Anlik.TunelAdresi = "https://yeni.trycloudflare.com";
        var kapali = new SahteSsh();
        var basladi = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var birak = new ManualResetEventSlim();
        var okuma = 0;
        ISshOrtami Ortam(Action<string> yaz)
        {
            if (yaz != null) return kapali;
            switch (Interlocked.Increment(ref okuma))
            {
                case 1: return acik;
                case 2:
                    basladi.SetResult();
                    if (!birak.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                    return acik;
                default: return kapali;
            }
        }

        var yol = Path.GetTempFileName();
        File.WriteAllLines(yol, new[] { acik.Anlik.TunelAdresi, "K7M2QX" });
        using var oturum = new UzakDestekOturumu(Ortam, _ => { }, Array.Empty<TcpConnectionInformation>,
            null, null, yol);
        try
        {
            await oturum.Yenile(simdi);
            Assert.Equal((acik.Anlik.TunelAdresi, "Destek kodu: K7M2QX", true, true), oturum.Gorunum(simdi, false));
            Assert.Equal(((string)null, "", false, true), oturum.Gorunum(simdi, true));
            await oturum.Yokla(simdi.AddSeconds(14), false);
            Assert.Equal(1, okuma);
            var eski = oturum.Yokla(simdi.AddSeconds(15), false);
            await basladi.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await oturum.Yokla(bitis, false);
            Assert.Equal(2, okuma);
            Assert.True(oturum.Durum.Acik);
            Assert.Equal(((string)null, "", false, true), oturum.Gorunum(bitis, false));

            Akis(kapali).Yurut(DestekIslemi.Kapat);
            await oturum.Yenile(bitis).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(oturum.Durum.Acik);
            Assert.False(eski.IsCompleted);
            birak.Set();
            await eski;
            Assert.False(oturum.Durum.Acik);
            Assert.Null(oturum.Durum.TunelAdresi);
            Assert.Equal(((string)null, "", false, false), oturum.Gorunum(bitis, false));
        }
        finally
        {
            birak.Set();
            File.Delete(yol);
        }
    }

    [Fact]
    public async Task UcBildirimdeEgitmeniVeSureDoluncaYerelDestegiYoklar()
    {
        var simdi = new DateTime(2026, 1, 1);
        var ortam = new SahteSsh();
        ortam.Anlik.HizmetAcik = true;
        ortam.Anlik.Bitis = simdi.AddSeconds(4);
        int ssh = 0, tcp = 0;
        using var oturum = new UzakDestekOturumu(_ => { ssh++; return ortam; }, _ => { },
            () => { tcp++; return Array.Empty<TcpConnectionInformation>(); }, null, null, null);
        await oturum.Yenile(simdi);
        for (int i = 1; i <= 6; i++)
        {
            await oturum.Yokla(simdi.AddSeconds(i), false);
            Assert.Equal(i / 3, tcp);
            Assert.Equal(i < 4 ? 1 : 2, ssh);
            Assert.Equal(((string)null, "", false, true), oturum.Gorunum(simdi.AddSeconds(i), false));
        }
    }

    [Fact]
    public async Task OturumGecYanitiAtarKoduOnbellektenOkurVeBaglantiyiIzler()
    {
        var simdi = new DateTime(2026, 1, 1);
        var ortam = new SahteSsh();
        bool hata = false;
        var log = new List<string>();
        var sunucu = new KodSunucusu();
        using var yanitla = sunucu.Yanitla;
        var yol = Path.GetTempFileName();
        var baglantilar = new List<TcpConnectionInformation>();
        using var oturum = new UzakDestekOturumu(_ => hata ? throw new IOException() : ortam,
            log.Add, baglantilar.ToArray,
            () => sunucu, () => @"PC\Öğrenci", yol);
        const string adres = "https://yeni.trycloudflare.com";
        try
        {
            ortam.Anlik.HizmetAcik = true;
            ortam.Anlik.Bitis = simdi.AddHours(1);
            ortam.Anlik.TunelAdresi = "https://api.trycloudflare.com";
            await oturum.Yenile(simdi);
            Assert.Null(oturum.Durum.TunelAdresi);
            Assert.Equal(0, sunucu.Istek);

            ortam.Anlik.TunelAdresi = "https://eski.trycloudflare.com";
            await oturum.Yenile(simdi);
            var eski = oturum.KodIslemi;
            await sunucu.Basladi.Task.WaitAsync(TimeSpan.FromSeconds(5));
            ortam.Anlik.TunelAdresi = adres;
            await oturum.Yenile(simdi);
            await oturum.KodIslemi;
            Assert.Equal("Destek kodu: K7M2QX", oturum.Gorunum(simdi, false).KodMetni);
            yanitla.Set();
            await eski;
            Assert.Equal(new[] { adres, "K7M2QX" }, File.ReadAllLines(yol));
            Assert.Equal(GunlukSatiri.DestekKodu("K7M2QX"), Assert.Single(log));

            ortam.Anlik.TunelAdresi = null;
            await oturum.Yenile(simdi);
            Assert.False(oturum.Gorunum(simdi, false).KodVar);
            ortam.Anlik.TunelAdresi = adres;
            await oturum.Yenile(simdi);
            await oturum.KodIslemi;
            Assert.True(oturum.Gorunum(simdi, false).KodVar);
            Assert.Equal(2, sunucu.Istek);

            ortam.Anlik.Bitis = null;
            await oturum.Yenile(simdi);
            Assert.Equal(((string)null, "", false, true), oturum.Gorunum(simdi, false));
            hata = true;
            await oturum.Yenile(simdi);
            Assert.Null(oturum.Durum);
            Assert.Equal(((string)null, "", false, true), oturum.Gorunum(simdi, false));
            Assert.Equal(new[] { adres, "K7M2QX" }, File.ReadAllLines(yol));
            File.Delete(yol);
            hata = false;
            ortam.Anlik.Bitis = simdi.AddHours(1);
            await oturum.Yenile(simdi);
            await oturum.KodIslemi;
            Assert.Equal("Destek kodu: K7M2QX", oturum.Gorunum(simdi, false).KodMetni);
            Assert.Equal(2, sunucu.Istek);

            baglantilar.Add(new Baglanti());
            for (int i = 0; i < 3; i++) await oturum.Yokla(simdi, false);
            Assert.True(oturum.EgitmenBagli);
            Assert.Equal("Eğitmen bağlandı", log[^1]);
            baglantilar.Clear();
            for (int i = 0; i < 3; i++) await oturum.Yokla(simdi, false);
            Assert.False(oturum.EgitmenBagli);
            Assert.Equal("Eğitmen ayrıldı", log[^1]);
            baglantilar.Add(new Baglanti());
            for (int i = 0; i < 3; i++) await oturum.Yokla(simdi, false);
            Akis(ortam).Yurut(DestekIslemi.Kapat);
            Assert.Contains("kapat", ortam.Sira);
            ortam.Anlik.HizmetAcik = false;
            await oturum.Yenile(simdi);
            Assert.False(oturum.Durum.Acik);
            Assert.False(oturum.Gorunum(simdi, false).KodVar);
            Assert.False(oturum.EgitmenBagli);
            Assert.Equal("Eğitmen ayrıldı", log[^1]);
        }
        finally
        {
            yanitla.Set();
            File.Delete(yol);
        }
    }

    private static DestekAkisi Akis(SahteSsh ortam, List<string> log = null)
    {
        Action<string> yaz = log == null ? _ => { } : log.Add;
        return new DestekAkisi(_ => ortam, yaz, yaz, null, () => { });
    }

    [Fact]
    public void DurumKomutuAyniAndaMetniVeCikisKodunuBelirler()
    {
        var ortam = new SahteSsh();
        var log = new List<string>();
        var simdi = DateTimeOffset.Now;
        ortam.Anlik.HizmetAcik = true;
        ortam.Anlik.Bitis = simdi.LocalDateTime;
        var akis = Akis(ortam, log);
        Assert.Equal(1, Konsol.DestekCalistir(Secenekler.Oku(["--uzak-destek", "durum"]), akis, _ => { }, log.Add));
        Assert.Equal(akis.DurumOku().Metin(simdi.LocalDateTime), Assert.Single(log));
    }

    [Fact]
    public async Task PeriyodikOkumaSessizKalirKapatmaAdaptoruGunlugeYazar()
    {
        var log = new List<string>();
        using var oturum = new UzakDestekOturumu(yaz => new SahteSsh { AdaptorGunlugu = yaz },
            log.Add, () => Array.Empty<TcpConnectionInformation>(), () => new KodSunucusu(),
            () => "ogrenci", null);

        await oturum.Yenile(DateTime.Now);
        await oturum.Yenile(DateTime.Now);
        Assert.NotNull(oturum.Durum);
        Assert.Empty(log);

        new DestekAkisi(yaz => new SahteSsh { AdaptorGunlugu = yaz }, log.Add, log.Add, null, null).Yurut(DestekIslemi.Kapat);
        Assert.Contains("Kapatma betiği çalıştı.", log);
        Assert.Equal(GunlukSatiri.DestekBitti(false), log[^1]);
    }

    internal sealed class SahteSsh : ISshOrtami
    {
        public readonly List<string> Sira = new();
        public readonly List<(string Betik, DateTimeOffset Bitis)> Gorevler = new();
        public string GecisYolu;
        public readonly SshDurumAnlik Anlik = new();
        public string Bilesen = "Installed";
        public bool Siliniyor;
        public int HizmetKodu = 1060;
        public string Ayar = "";
        public bool DuvarKapali;
        public bool KapatmaHatasi;
        public bool KokGuvenilmez;
        public bool GorevHatasi;
        public bool GecisHatasi;
        public Func<bool> EskiAd = () => true;
        public bool EskiAdVar() => EskiAd();
        public int MsiKodu;
        public bool AyarVar { get; private set; }
        public bool SilinmeBayragiVar() => Siliniyor;
        public Action<string> AdaptorGunlugu;
        public SshDurumAnlik DurumOku()
        {
            AdaptorGunlugu?.Invoke("Tünel durumu okunamadı.");
            return Anlik;
        }
        public string Protokol;
        public bool TunelHatasi;
        public int DurdurmaSayisi;
        public Func<Action<string>, Action<IndirmeDurumu>, CancellationToken, string> Program = (_, _, _) => "cloudflared.exe";
        public Action YerelAdimi;
        public string TunelProgramiHazirla(Action<string> log, Action<IndirmeDurumu> indirme, CancellationToken iptal) =>
            Program(log, indirme, iptal);
        public string TunelBaslat(string exe, string protokol)
        {
            Assert.Equal("cloudflared.exe", exe);
            // Güvenlik sırası: tünel yalnız yerel ağ kuralı doğrulandıktan sonra başlar.
            Assert.Equal("doğrula", Sira[^1]);
            Protokol = protokol;
            if (TunelHatasi) throw new IOException("Ağ yok");
            return "INF | https://bir-iki.trycloudflare.com |";
        }
        public void TunelDurdur() => DurdurmaSayisi++;
        public int DenemeSayisi;
        public bool BetikEngelli;
        public void KapatBetiginiDene()
        {
            DenemeSayisi++;
            if (BetikEngelli) throw new InvalidOperationException("betik çalıştırma devre dışı");
        }
        public Func<bool> TunelIzi = () => true;
        public bool TunelIziVar() => TunelIzi();

        private bool duvarHazir;

        private sealed class DuvarOturumu : IDisposable
        {
            public SahteSsh Ortam;
            public void Dispose() => Ortam.duvarHazir = false;
        }

        public IDisposable GuvenlikDuvariniHazirla()
        {
            Assert.False(duvarHazir);
            duvarHazir = true;
            return new DuvarOturumu { Ortam = this };
        }

        private void DuvarAdimi(string ad)
        {
            Assert.True(duvarHazir);
            Sira.Add(ad);
        }
        public void TunelAdresiYaz(string adres)
        {
            Anlik.TunelAdresi = adres;
            Anlik.TunelDenenmis = true;
        }

        public string OpenSshDurumuOku() => Bilesen;
        public int HizmetSorguKoduOku() => HizmetKodu;
        public string HizmetYoluOku() => Path.GetFullPath("sshd.exe");
        public void HazirlikEngeliKoy() => DuvarAdimi("engel");
        public void HizmetiDurdur() => Sira.Add("durdur");
        public void HizmetiYenidenBaslat() => Sira.Add("yenile");
        public void YerelAgKuraliniAyarla()
        {
            YerelAdimi?.Invoke();
            DuvarAdimi("yerel");
        }

        public void HizmetiBaslat()
        {
            Sira.Add("başlat");
            AyarVar = Ayar != null;
        }

        public void KapanisGorevleriniKaydet(string betik, DateTimeOffset bitis)
        {
            Sira.Add("görev");
            if (GorevHatasi) throw new InvalidOperationException("hizmet kurulamadı");
            Gorevler.Add((betik, bitis));
        }

        public void EskiAdlariGecir(string betik)
        {
            Sira.Add("geçiş");
            GecisYolu = betik;
            if (GecisHatasi) throw new InvalidOperationException("geçiş hatası");
        }

        public void YerelAgiDogrulaVeEngeliKaldir()
        {
            DuvarAdimi("doğrula");
            if (DuvarKapali) throw new InvalidOperationException("Windows Guvenlik Duvari kapali");
        }

        public void OpenSshMsiKullan(Action<Func<string, int>> kur) => kur(kip =>
        {
            Sira.Add(kip);
            HizmetKodu = 0;
            return MsiKodu;
        });

        public string KapatBetigiHazirla()
        {
            Sira.Add("betik");
            if (KokGuvenilmez) throw new UnauthorizedAccessException();
            return @"C:\KartOnar\kapat.ps1";
        }

        public void KapatBetigiCalistir()
        {
            AdaptorGunlugu?.Invoke("Kapatma betiği çalıştı.");
            Sira.Add("kapat");
            if (KapatmaHatasi) throw new IOException("kapatma hatası");
        }

        public void SshDizininiSertlestir(Action durdur) => Sira.Add("izin");

        public string YazilanAyar { get; private set; }

        public void AyarVeAnahtarYaz(Func<string, string, string> ayarla, string anahtar, Func<string> hizmetYolu)
        {
            YazilanAyar = ayarla(Ayar, "yöneticiler");
            Assert.Contains("PasswordAuthentication no", YazilanAyar);
            Assert.Equal(UzakDestek.Anahtar, anahtar);
            Assert.Equal(Path.GetFullPath("sshd.exe"), hizmetYolu());
            Sira.Add("ayar");
        }
    }

    [Fact]
    public void EksikHizmetEngelAltindaKurulurVeSureYenilenir()
    {
        var ortam = new SahteSsh { MsiKodu = 3010 };
        var simdi = new DateTimeOffset(2026, 12, 19, 23, 45, 0, TimeSpan.FromHours(3));
        var log = new List<string>();
        var destek = new UzakDestek(ortam, log.Add, () => simdi);
        destek.Ac();
        Assert.Equal("betik engel izin /i izin durdur başlat ayar yerel görev yenile doğrula", string.Join(" ", ortam.Sira));
        Assert.True(destek.YenidenBaslat);
        Assert.Contains(GunlukSatiri.WindowsBaslat, log);
        var engel = WindowsSshOrtami.HazirlikEngeliKoyBetigi;
        Assert.Contains("-Action Block", engel);
        Assert.Contains("-RemoteAddress LocalSubnet", WindowsSshOrtami.YerelAgKuraliniAyarlaBetigi);
        Assert.Contains("-Direction Inbound -Protocol TCP -LocalPort 22", engel);
        var kayit = Assert.Single(ortam.Gorevler);
        Assert.Equal(@"C:\KartOnar\kapat.ps1", kayit.Betik);
        Assert.Equal(simdi.AddHours(2), kayit.Bitis);
        Assert.Contains("2026-12-19T22:45:00.0000000Z", WindowsSshOrtami.KapanisGoreviXml(kayit.Betik, kayit.Bitis));
        var son = WindowsSshOrtami.YerelAgiDogrulaVeEngeliKaldirBetigi;
        Assert.Contains("ActiveStore", son);
        Assert.Contains("RemoteAddress -notcontains 'LocalSubnet'", son);
        Assert.EndsWith("Remove-NetFirewallRule -Name KartOnar-SSH-Hazirlik", son);

        simdi = simdi.AddMinutes(30);
        ortam.Sira.Clear();
        destek.Ac();
        Assert.Equal("betik engel izin izin başlat ayar yerel görev yenile doğrula", string.Join(" ", ortam.Sira));
        var yeni = ortam.Gorevler[^1];
        Assert.Equal(simdi.AddHours(2), yeni.Bitis);
        Assert.Contains("2026-12-19T23:15:00.0000000Z", WindowsSshOrtami.KapanisGoreviXml(yeni.Betik, yeni.Bitis));
    }

    [Fact]
    public void IndirmeSshIleBirlikteSurerSatirlariTunelAdimindaYazilir()
    {
        using var basladi = new ManualResetEventSlim();
        using var sshBitti = new ManualResetEventSlim();
        var log = new List<string>();
        var olaylar = new List<string>();
        var ortam = new SahteSsh
        {
            Program = (yaz, ilerlet, _) =>
            {
                yaz("indirme 1");
                ilerlet(new IndirmeDurumu(1, 10, TimeSpan.FromSeconds(1), false));
                basladi.Set();
                if (!sshBitti.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                yaz("indirme 2");
                ilerlet(new IndirmeDurumu(10, 10, TimeSpan.FromSeconds(2), true));
                return "cloudflared.exe";
            }
        };
        ortam.YerelAdimi = () => Assert.True(basladi.Wait(TimeSpan.FromSeconds(10)));
        new UzakDestek(ortam, satir =>
        {
            log.Add(satir);
            // Biriken satır yazıldığında SSH adımları bitmiştir; indirme bundan sonra sürer.
            if (satir == "indirme 1") sshBitti.Set();
        }, null, olaylar.Add, d => olaylar.Add("ilerleme " + d.Alinan)).Ac();

        Assert.Equal("betik engel izin /i izin durdur başlat ayar yerel görev yenile doğrula", string.Join(" ", ortam.Sira));
        Assert.Equal(new[] { "Cloudflare tüneli açılıyor.", "indirme 1", "indirme 2", "Tünel açıldı." }, log.ToArray()[^4..]);
        Assert.Equal(new[]
        {
            "OpenSSH durumu denetleniyor…", "Kapatma betiği hazırlanıyor…", "Eski tünel kapatılıyor…",
            "Güvenlik duvarı ayarlanıyor…", "SSH izinleri denetleniyor…", "OpenSSH kurulumu denetleniyor…",
            "OpenSSH kuruluyor…", "SSH izinleri denetleniyor…", "SSH yapılandırılıyor…", "SSH yapılandırılıyor…",
            "Güvenlik duvarı ayarlanıyor…", "Kapanış görevleri kaydediliyor…", "SSH hizmeti yeniden başlatılıyor…",
            "Yerel ağ erişimi açılıyor…", UzakDestek.YerelAgHazir + " · Tünel programı hazırlanıyor…",
            "ilerleme 10", UzakDestek.YerelAgHazir + " · Tünel açılıyor…"
        }, olaylar);
        Assert.DoesNotContain(log, satir => satir.Contains(UzakDestek.YerelAgHazir));
    }

    [Fact]
    public void EkranBildirimiHatasiSshKapatmayiEngellemez()
    {
        var ortam = new SahteSsh();
        Assert.Throws<IOException>(() => new UzakDestek(ortam, _ => { }, etkinAdim: ad =>
        {
            if (ad.StartsWith("Güvenlik") || ad.StartsWith("SSH kapatılıyor")) throw new IOException();
        }).Ac());
        Assert.Contains("kapat", ortam.Sira);
    }

    [Fact]
    public void TunelAdimiHatasindaIndirmeSahipsizKalmaz()
    {
        bool durdu = false;
        var ortam = new SahteSsh
        {
            Program = (_, _, iptal) =>
            {
                iptal.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                durdu = iptal.IsCancellationRequested;
                throw new OperationCanceledException(iptal);
            }
        };
        new UzakDestek(ortam, _ => { }, etkinAdim: ad =>
        {
            if (ad.StartsWith(UzakDestek.YerelAgHazir)) throw new IOException();
        }).Ac();
        Assert.True(durdu);
        Assert.DoesNotContain("kapat", ortam.Sira);
    }

    [Fact]
    public void SshHatasindaOnceErisimKapanirSonraIndirmeTemizlenir()
    {
        var log = new List<string>();
        var adimlar = new List<string>();
        var temizlendi = false;
        SahteSsh ortam = null;
        ortam = new SahteSsh
        {
            DuvarKapali = true,
            Program = (yaz, _, iptal) =>
            {
                yaz("indirme");
                Assert.True(iptal.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)));
                Assert.Equal("kapat", ortam.Sira[^1]);
                temizlendi = true;
                throw new OperationCanceledException(iptal);
            }
        };
        var hata = Assert.Throws<InvalidOperationException>(new UzakDestek(ortam, log.Add, null, adimlar.Add).Ac);
        Assert.Contains("Windows Guvenlik Duvari kapali", hata.InnerException.Message);
        Assert.True(temizlendi);
        Assert.Null(ortam.Protokol);
        Assert.DoesNotContain("indirme", log);
        Assert.DoesNotContain(adimlar, a => a.Contains(UzakDestek.YerelAgHazir));
    }

    [Fact]
    public void IndirmeHatasiYerelSshyiKapatmaz()
    {
        var log = new List<string>();
        var ortam = new SahteSsh { Program = (_, _, _) => throw new InvalidDataException("SHA256 uyuşmuyor") };
        new UzakDestek(ortam, log.Add).Ac();
        Assert.Null(ortam.Protokol);
        Assert.DoesNotContain("kapat", ortam.Sira);
        Assert.Contains(GunlukSatiri.TunelAcilamadi + " SHA256 uyuşmuyor", log);
    }

    internal static string[] PowerShell(string betik)
    {
        var metin = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8\n" + betik;
        using var surec = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe",
            "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(metin)))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        var hata = surec.StandardError.ReadToEndAsync();
        var cikti = surec.StandardOutput.ReadToEnd();
        surec.WaitForExit();
        Assert.True(surec.ExitCode == 0, hata.Result);
        return cikti.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }

    // Güvenlik duvarı komutları sahtedir; bilgisayarın kuralları değişmez.
    [Fact]
    public void YalnizTam22IzinKurallariKapatilir()
    {
        if (!OperatingSystem.IsWindows()) return;
        const string sahte = @"
$kurallar = @(); $portlar = @{}; $script:tek = 0
function Kural($ad, $protokol, $port, $yon = 'Inbound', $eylem = 'Allow', $etkin = 'True', $toplu = $true) {
    $script:kurallar += [pscustomobject]@{ InstanceID = $ad; Direction = $yon; Action = $eylem; Enabled = $etkin }
    $script:portlar[$ad] = [pscustomobject]@{ InstanceID = $ad; Protocol = $protokol; LocalPort = $port; Toplu = $toplu }
}
Kural 'tcp' 'TCP' '22'
Kural 'alti' '6' '22'
Kural 'any' 'Any' '22'
Kural 'coklu' 'TCP' @('80', '22')
Kural 'eksik' 'TCP' '22' -toplu $false
Kural 'aralik' 'TCP' '20-25'
Kural 'hepsi' 'TCP' 'Any'
Kural 'benzer' 'TCP' '2222'
Kural 'udp' 'UDP' '22'
Kural 'giden' 'TCP' '22' -yon 'Outbound'
Kural 'engel' 'TCP' '22' -eylem 'Block'
Kural 'kapali' 'TCP' '22' -etkin 'False'
function Get-NetFirewallRule {
    [CmdletBinding()] param($Direction, $Action, $Enabled, $Name)
    if ($Name) { return }
    $kurallar | Where-Object { $_.Direction -eq $Direction -and $_.Action -eq $Action -and $_.Enabled -eq $Enabled }
}
function Get-NetFirewallPortFilter {
    param([Parameter(ValueFromPipeline)]$Kural)
    process {
        if ($Kural) { $script:tek++; $portlar[$Kural.InstanceID] }
        else { $portlar.Values | Where-Object Toplu }
    }
}
function Disable-NetFirewallRule { param([Parameter(ValueFromPipeline)]$Kural) process { [Console]::WriteLine($Kural.InstanceID) } }
function Remove-NetFirewallRule { param([Parameter(ValueFromPipeline)]$Kural) process { } }
function New-NetFirewallRule { param($Name, $DisplayName, $Direction, $Action, $Profile, $Protocol, $LocalPort, $RemoteAddress)
    [Console]::WriteLine(""yeni $Name $RemoteAddress"") }
";
        Assert.Equal(new[] { "tcp", "alti", "any", "coklu", "eksik", "yeni KartOnar-SSH LocalSubnet", "tek sorgu 1" },
            PowerShell(sahte + WindowsSshOrtami.YerelAgKuraliniAyarlaBetigi + "\n[Console]::WriteLine(\"tek sorgu $tek\")"));
    }

    [Fact]
    public void EskiAdlarYeniBetikleVeKorunanSureyleGecer()
    {
        var ortam = new SahteSsh();
        var log = new List<string>();
        Assert.True(new UzakDestek(ortam, log.Add).EskiAdlariGecir());
        Assert.Equal("betik geçiş", string.Join(" ", ortam.Sira));
        var betik = WindowsSshOrtami.GecisBetigi(ortam.GecisYolu);
        // Görevler yeni kapatma betiğini çalıştırır; eski tetikleyici (ör. iki saatlik süre) korunur.
        Assert.Contains(@"-File ""C:\KartOnar\kapat.ps1""", betik);
        Assert.Contains("-Trigger $gorev.Triggers", betik);
        Assert.DoesNotContain("New-ScheduledTaskTrigger", betik);
        foreach (var ek in new[] { "", "-Hazirlik", "-Acilis", "-Sure" })
        {
            Assert.Contains("'DeneyapOnar-SSH" + ek + "'", betik);
            Assert.Contains("'KartOnar-SSH" + ek + "'", betik);
        }
        // Kural adı değiştirilmeden önce görünen ad güncellenir; yarıda kalan geçiş yinelenebilir.
        Assert.True(betik.IndexOf("-NewDisplayName", StringComparison.Ordinal) <
            betik.IndexOf("Rename-NetFirewallRule", StringComparison.Ordinal));
        Assert.True(betik.IndexOf("Register-ScheduledTask", StringComparison.Ordinal) <
            betik.IndexOf("Unregister-ScheduledTask", StringComparison.Ordinal));
        // Süre görevi: geçmiş tarihli tetikleyici taşınmaz, hata destek kapatmaya döner.
        var sure = betik.IndexOf("Eski destek suresi dolmus", StringComparison.Ordinal);
        Assert.True(sure > 0 && sure < betik.IndexOf("Register-ScheduledTask -TaskName $k[1]", StringComparison.Ordinal));
        Assert.Contains("@('DeneyapOnar-SSH-Sure', 'KartOnar-SSH-Sure', $true)", betik);
        Assert.Contains("@('DeneyapOnar-SSH-Acilis', 'KartOnar-SSH-Acilis', $false)", betik);
        // Yeni adlı görev varsa ezilmez; yalnız eski görev silinir.
        var gorevler = betik.Substring(betik.IndexOf("foreach ($k in @(@('DeneyapOnar-SSH-Acilis'", StringComparison.Ordinal));
        Assert.Contains("if (-not (Get-ScheduledTask -TaskPath '\\' -TaskName $k[1]", gorevler);
        Assert.DoesNotContain("-Force", gorevler);
        Assert.DoesNotContain(log, s => s.Contains("başarısız"));
    }

    [Fact]
    public void EskiAdYoksaBetikCalismaz()
    {
        var ortam = new SahteSsh { EskiAd = () => false };
        Assert.True(new UzakDestek(ortam, _ => { }).EskiAdlariGecir());
        Assert.Empty(ortam.Sira);
    }

    [Fact]
    public void OnDenetimOkunamazsaGecisBetigiCalisir()
    {
        var ortam = new SahteSsh { EskiAd = () => throw new IOException("okunamadı") };
        Assert.True(new UzakDestek(ortam, _ => { }).EskiAdlariGecir());
        Assert.Equal("betik geçiş", string.Join(" ", ortam.Sira));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void EskiAdGecisiBasarisizsaDestekKapatilir(bool kapatmaHatasi, bool sonuc)
    {
        var ortam = new SahteSsh { GecisHatasi = true, KapatmaHatasi = kapatmaHatasi };
        var log = new List<string>();
        Assert.Equal(sonuc, new UzakDestek(ortam, log.Add).EskiAdlariGecir());
        Assert.Equal("betik geçiş betik kapat", string.Join(" ", ortam.Sira));
        Assert.Equal(kapatmaHatasi, log.Exists(s => s.StartsWith(GunlukSatiri.KapatmaHatasi(""), StringComparison.Ordinal) &&
            s.EndsWith("kapatma hatası", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("InstallPending", false, 0)]
    [InlineData("UninstallPending", false, 0)]
    [InlineData("Installed", true, 0)]
    [InlineData("Installed", false, 1072)]
    public void BekleyenKurulumdaDegisiklikYapilmaz(string bilesen, bool siliniyor, int kod)
    {
        var ortam = new SahteSsh { Bilesen = bilesen, Siliniyor = siliniyor, HizmetKodu = kod };
        var hata = Assert.Throws<InvalidOperationException>(new UzakDestek(ortam, _ => { }).Ac);
        Assert.Contains(UzakDestek.BekleyenKurulum, hata.Message);
        Assert.Empty(ortam.Sira);
    }

    [Theory]
    [InlineData(null, false, "sshd_config oluşmadı")]
    [InlineData("Include ek.conf", false, "include")]
    [InlineData("", true, "Windows Guvenlik Duvari kapali")]
    public void AcmaHatasindaKapatmaDenenirAsilHataKorunur(string ayar, bool duvarKapali, string mesaj)
    {
        var ortam = new SahteSsh { Ayar = ayar, DuvarKapali = duvarKapali, KapatmaHatasi = duvarKapali };
        var log = new List<string>();
        var hata = Assert.Throws<InvalidOperationException>(new UzakDestek(ortam, log.Add).Ac);
        Assert.Contains(mesaj, hata.InnerException.Message);
        Assert.EndsWith("betik kapat", string.Join(" ", ortam.Sira));
        if (duvarKapali) Assert.Contains(log, s => s.Contains("kapatma hatası"));
    }

    [Fact]
    public void GuvenilmeyenKokteKapatmaBetigiCalistirilmaz()
    {
        var ortam = new SahteSsh { KokGuvenilmez = true };
        var hata = Assert.Throws<InvalidOperationException>(new UzakDestek(ortam, _ => { }).Kapat);
        Assert.IsType<UnauthorizedAccessException>(hata.InnerException);
        Assert.Equal(new[] { "betik" }, ortam.Sira);
    }

    [Theory]
    [InlineData(false, null, "kapalı", 1, 0, 0)]
    [InlineData(true, null, "çalışıyor, kapanış görevi bulunamadı", 1, 1, 1)]
    [InlineData(true, -1, "kapanış bekleniyor", 1, 1, 1)]
    [InlineData(true, 0, "kapanış bekleniyor", 1, 1, 1)]
    [InlineData(true, 1, "açık • 00:00:01 kaldı", 0, 1, 0)]
    [InlineData(true, 7200, "açık • 02:00:00 kaldı", 0, 1, 0)]
    public void DurumVeCikisKodlari(bool acik, int? saniye, string metin, int ac, int kapat, int durum)
    {
        var simdi = new DateTime(2026, 12, 19, 23, 45, 0);
        var ortam = new SahteSsh();
        ortam.Anlik.MakineAdi = "PC";
        ortam.Anlik.HizmetAcik = acik;
        ortam.Anlik.Bitis = saniye.HasValue ? simdi.AddSeconds(saniye.Value) : null;
        var sonuc = new UzakDestek(ortam, _ => { }).DurumOku();
        Assert.Equal("PC • Wi-Fi bilinmiyor" + Environment.NewLine + "IPv4 bilinmiyor" + Environment.NewLine + "SSH " + metin, sonuc.Metin(simdi));
        Assert.Equal(ac, sonuc.CikisKodu("ac", false, simdi));
        Assert.Equal(kapat, sonuc.CikisKodu("kapat", false, simdi));
        Assert.Equal(durum, sonuc.CikisKodu("durum", false, simdi));
        foreach (var hedef in new[] { "ac", "kapat", "durum" })
            Assert.Equal(1, sonuc.CikisKodu(hedef, true, simdi));
    }

    [Fact]
    public void AgBilgisiSsidVeTekilYerelIpv4AdresleriniGosterir()
    {
        var ip = IPAddress.Parse("192.168.1.2");
        var sonuc = DestekDurumu.Olustur(new SshDurumAnlik
        {
            MakineAdi = "PC",
            WifiCiktisi = " BSSID : 00:01\r\n  SSID  : Atölye 1\r\n",
            Ipler = new[] { IPAddress.Loopback, IPAddress.IPv6Loopback, ip, ip, IPAddress.Parse("169.254.1.2") }
        });
        Assert.Equal("PC • Wi-Fi Atölye 1" + Environment.NewLine + "IPv4 192.168.1.2", sonuc.Ag);
    }
}
