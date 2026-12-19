using System;
using System.IO;
using System.Net;
using DeneyapOnar;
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
        var yenidenBaslat = DestekPlani.SshdKur(() =>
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
        var yenidenBaslat = DestekPlani.SshdKur(() => kipler.Count == 4, kip =>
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
        var yenidenBaslat = DestekPlani.SshdKur(() => adet == hazir, kip => ++adet == hazir ? kod : 0);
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
            DestekPlani.SshdKur(() => adet == 4, kip => ++adet == adim ? kod : 0));
        Assert.Equal(adim, adet);
        Assert.Equal(kod == 1618 ? KomutPolitikasi.MsiMesgul : "OpenSSH kurulumu başarısız. Çıkış kodu 1603", hata.Message);
    }

    [Fact]
    public void OnarimSonundaHizmetYoksaHataVerir()
    {
        int adet = 0;
        var hata = Assert.Throws<InvalidOperationException>(() =>
            DestekPlani.SshdKur(() => false, kip => { adet++; return 0; }));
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
            DestekPlani.SshdKur(() => false, kip => { adet++; return kod; }));
        Assert.Equal(1, adet);
        Assert.Equal(DestekPlani.BekleyenKurulum, hata.Message);
    }

    [Theory]
    [InlineData("Installed", 1072, true)]
    [InlineData("InstallPending", 0, true)]
    [InlineData("UninstallPending", 1060, true)]
    [InlineData("Installed", 0, false)]
    [InlineData("NotPresent", 1060, false)]
    public void BekleyenOpenSsh(string durum, int kod, bool bekliyor) =>
        Assert.Equal(bekliyor, DestekPlani.Bekliyor(durum, kod));

    [Theory]
    [InlineData("S-1-5-11", 0x200A9, true)]
    [InlineData("S-1-5-11", 0x116, false)]
    [InlineData("S-1-5-32-545", 0x10000, false)]
    [InlineData("S-1-1-0", 0x40, false)]
    [InlineData("S-1-3-0", 0x80000, false)]
    [InlineData("S-1-3-0", 0x40000, false)]
    public void PilotDizinIzinleri(string kim, int izin, bool uygun)
    {
        var acl = DestekPlani.Acl;
        var yazanlar = new System.Collections.Generic.List<string>();
        foreach (var sid in new[] { DestekPlani.Yoneticiler, DestekPlani.Sistem, kim })
            if (acl.Degistirebilir(sid == kim ? izin : 0x1F01FF)) yazanlar.Add(sid);
        Assert.Equal(uygun, acl.Guvenilir(DestekPlani.Yoneticiler, yazanlar));
    }

    [Theory]
    [InlineData("Match Group administrators\r\n AuthorizedKeysFile __PROGRAMDATA__/ssh/administrators_authorized_keys")]
    [InlineData("#PasswordAuthentication yes\nPasswordAuthentication yes\nMatch all\n passwordauthentication=yes\n")]
    [InlineData("  MATCH Group administrators\n PubkeyAuthentication no\n")]
    [InlineData("")]
    public void AnahtarZorunluVeTekrarEdilebilir(string girdi)
    {
        var ayar = DestekPlani.Ayarla(girdi, "yöneticiler");
        Assert.StartsWith("PasswordAuthentication no\r\n", ayar);
        Assert.Contains("AuthenticationMethods publickey", ayar);
        Assert.Contains("AllowGroups administrators \"yöneticiler\"", ayar);
        Assert.DoesNotContain("\nPasswordAuthentication yes", ayar);
        Assert.DoesNotContain("passwordauthentication=yes", ayar);
        Assert.Equal(ayar, DestekPlani.Ayarla(ayar, "yöneticiler"));
    }

    [Theory]
    [InlineData("ListenAddress 0.0.0.0:2222")]
    [InlineData("Include *.conf")]
    [InlineData("Port 2222")]
    [InlineData("TrustedUserCAKeys custom")]
    [InlineData("AllowGroups staff")]
    public void OzelSshAyari(string satir) => Assert.Throws<InvalidDataException>(() => DestekPlani.Ayarla(satir));

    [Fact]
    public void AclYalnizIkiSid()
    {
        Assert.False(DestekPlani.Acl.Miras);
        Assert.Equal(new[] { "S-1-5-32-544", "S-1-5-18" }, DestekPlani.Acl.TamYetkili);
    }

    [Fact]
    public void GeceYarisiVeYenileme()
    {
        var ilk = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.FromHours(3));
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 1, 30, 0, ilk.Offset), DestekPlani.Bitis(ilk));
        Assert.Equal(ilk.AddHours(3), DestekPlani.Bitis(ilk.AddHours(1)));
    }

    [Theory]
    [InlineData("127.1.2.3", false)]
    [InlineData("169.254.0.1", false)]
    [InlineData("169.253.0.1", true)]
    [InlineData("0.0.0.0", false)]
    [InlineData("fe80::1", false)]
    [InlineData("192.168.1.10", true)]
    [InlineData("10.1.2.3", true)]
    public void Ip(string adres, bool beklenen) => Assert.Equal(beklenen, DestekPlani.Yerel(IPAddress.Parse(adres)));

    [Theory]
    [InlineData("S-1-5-18", "S-1-5-32-544", true)]
    [InlineData("S-1-5-32-544", "S-1-5-18", true)]
    [InlineData("S-1-5-21-42", "S-1-5-18", false)]
    [InlineData("S-1-5-18", "S-1-5-11", false)]
    public void SshSahipVeYazmaIzni(string sahip, string yazan, bool uygun) =>
        Assert.Equal(uygun, DestekPlani.Acl.Guvenilir(sahip, new[] { yazan }));

    [Fact]
    public void HepsiniOnarKartTakiliDegilkenPortuAtlar()
    {
        var m = Manifest.Oku();
        var port = new PortKontrol(null, m);
        Assert.False(TopluOnarim.Uygun(port, new Sonuc(Durum.Hata, "kart yok", kartTakiliDegil: true)));
        Assert.True(TopluOnarim.Uygun(port, new Sonuc(Durum.Hata, "port meşgul")));
        Assert.False(TopluOnarim.Uygun(port, new Sonuc(Durum.Uyari, "eski")));
        Assert.False(TopluOnarim.Uygun(port, null));
        Assert.True(TopluOnarim.Uygun(new IdeKontrol(null, "2"), new Sonuc(Durum.Hata, "ide")));
    }
}
