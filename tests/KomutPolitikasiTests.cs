using System;
using System.Collections.Generic;
using System.IO;
using KartOnar;
using Xunit;

public class KomutPolitikasiTests
{
    [Fact]
    public void PowerShellClixmlHatasindanAsilNedenKalir()
    {
        const string clixml = "#< CLIXML\r\n<Objs><Obj S=\"progress\"><AV>Preparing modules</AV></Obj>" +
            "<S S=\"Error\">60 saniyede tunel adresi alinamadi. A &amp; B_x000D__x000A_</S>" +
            "<S S=\"Error\">At line:1 char:5_x000D__x000A_</S><S S=\"Error\">+ throw 'x'_x000D__x000A_</S>" +
            "<S S=\"Error\">    + CategoryInfo : y_x000D__x000A_</S><S S=\"Error\"> _x000D__x000A_</S></Objs>";
        Assert.Equal("60 saniyede tunel adresi alinamadi. A & B" + Environment.NewLine + "At line:1 char:5",
            KomutPolitikasi.PowerShellHatasi(clixml));
        foreach (var metin in new[] { null, "", "düz hata", "#< CLIXML\n<Objs></Objs>" })
            Assert.Equal(metin, KomutPolitikasi.PowerShellHatasi(metin));
    }

    [Theory]
    [InlineData(KomutAraci.MsiKur, 0, false, false)]
    [InlineData(KomutAraci.MsiKur, 3010, true, false)]
    [InlineData(KomutAraci.MsiKur, 1641, true, false)]
    [InlineData(KomutAraci.MsiKaldir, 0, false, false)]
    [InlineData(KomutAraci.MsiKaldir, 1605, false, true)]
    [InlineData(KomutAraci.MsiKaldir, 3010, true, false)]
    [InlineData(KomutAraci.MsiKaldir, 1641, true, false)]
    [InlineData(KomutAraci.Nsis, 0, false, false)]
    [InlineData(KomutAraci.Nsis, 3010, true, false)]
    [InlineData(KomutAraci.Nsis, 1641, true, false)]
    [InlineData(KomutAraci.Pnputil, 0, false, false)]
    [InlineData(KomutAraci.Pnputil, 259, false, true)]
    [InlineData(KomutAraci.Pnputil, 3010, true, true)]
    [InlineData(KomutAraci.ArduinoCli, 0, false, false)]
    [InlineData(KomutAraci.PowerShell, 0, false, false)]
    [InlineData(KomutAraci.Expand, 0, false, false)]
    [InlineData(KomutAraci.Netsh, 0, false, false)]
    [InlineData(KomutAraci.Takeown, 0, false, false)]
    [InlineData(KomutAraci.Varsayilan, 0, false, false)]
    public void BasariliVeYenidenBaslatmaKodlari(KomutAraci arac, int kod, bool yenidenBaslat, bool bilgi)
    {
        var karar = KomutPolitikasi.Degerlendir(arac, kod);
        Assert.Equal(yenidenBaslat, karar.YenidenBaslat);
        Assert.Equal(bilgi, karar.Bilgi != null);
        if (arac == KomutAraci.Pnputil && yenidenBaslat)
            Assert.Contains("yeniden başlat", karar.Bilgi, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(KomutAraci.MsiKur, 1618, KomutPolitikasi.MsiMesgul)]
    [InlineData(KomutAraci.MsiKur, 1603, "msiexec başarısız. Çıkış kodu 1603")]
    [InlineData(KomutAraci.MsiKaldir, 1618, KomutPolitikasi.MsiMesgul)]
    [InlineData(KomutAraci.MsiKaldir, 1603, "msiexec başarısız. Çıkış kodu 1603")]
    [InlineData(KomutAraci.Nsis, 1, "NSIS başarısız. Çıkış kodu 1")]
    [InlineData(KomutAraci.Nsis, 2, "NSIS başarısız. Çıkış kodu 2")]
    [InlineData(KomutAraci.Pnputil, 1, "pnputil başarısız. Çıkış kodu 1")]
    [InlineData(KomutAraci.Pnputil, 1641, "pnputil başarısız. Çıkış kodu 1641")]
    [InlineData(KomutAraci.Pnputil, -536870353, "pnputil başarısız. Çıkış kodu -536870353")]
    [InlineData(KomutAraci.ArduinoCli, 1, "arduino-cli başarısız. Çıkış kodu 1")]
    [InlineData(KomutAraci.ArduinoCli, 3010, "arduino-cli başarısız. Çıkış kodu 3010")]
    [InlineData(KomutAraci.ArduinoCli, 1641, "arduino-cli başarısız. Çıkış kodu 1641")]
    [InlineData(KomutAraci.PowerShell, 1072, UzakDestek.BekleyenKurulum)]
    [InlineData(KomutAraci.PowerShell, 1, "Çıkış 1")]
    [InlineData(KomutAraci.Expand, 5, "expand başarısız. Çıkış kodu 5")]
    [InlineData(KomutAraci.Netsh, 1, "Çıkış 1")]
    [InlineData(KomutAraci.Takeown, 1, "Çıkış 1")]
    [InlineData(KomutAraci.Varsayilan, 2, "Çıkış 2")]
    public void HataKodlariFirlatir(KomutAraci arac, int kod, string beklenen)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => KomutPolitikasi.Degerlendir(arac, kod));
        Assert.Equal(beklenen, hata.Message);
    }

    [Theory]
    [InlineData(KomutAraci.PowerShell, 1, "  erişim engellendi\r\n", "Çıkış 1 • erişim engellendi")]
    [InlineData(KomutAraci.PowerShell, 1, null, "Çıkış 1")]
    [InlineData(KomutAraci.PowerShell, 1, "   ", "Çıkış 1")]
    [InlineData(KomutAraci.Varsayilan, 255, "sshd syntax error", "Çıkış 255 • sshd syntax error")]
    [InlineData(KomutAraci.Takeown, 1, "ERROR: access denied", "Çıkış 1 • ERROR: access denied")]
    [InlineData(KomutAraci.MsiKur, 1603, "   ", "msiexec başarısız. Çıkış kodu 1603")]
    public void HataIletiBicimiVeBosDetay(KomutAraci arac, int kod, string stderr, string beklenen)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => KomutPolitikasi.Degerlendir(arac, kod, stderr));
        Assert.Equal(beklenen, hata.Message);
    }

    [Fact]
    public void MsiMesgulKontrolYalniz1618deDurur()
    {
        KomutPolitikasi.MsiMesgulKontrol(0);
        KomutPolitikasi.MsiMesgulKontrol(1603);
        KomutPolitikasi.MsiMesgulKontrol(3010);
        KomutPolitikasi.MsiMesgulKontrol(1641);
        var hata = Assert.Throws<InvalidOperationException>(() => KomutPolitikasi.MsiMesgulKontrol(1618));
        Assert.Equal(KomutPolitikasi.MsiMesgul, hata.Message);
    }

    [Theory]
    [InlineData(KomutAraci.Expand, true, false)]
    [InlineData(KomutAraci.Pnputil, true, false)]
    [InlineData(KomutAraci.Netsh, true, false)]
    [InlineData(KomutAraci.Takeown, true, false)]
    [InlineData(KomutAraci.PowerShell, false, true)]
    [InlineData(KomutAraci.Varsayilan, false, true)]
    [InlineData(KomutAraci.MsiKur, false, false)]
    [InlineData(KomutAraci.MsiKaldir, false, false)]
    [InlineData(KomutAraci.Nsis, false, false)]
    [InlineData(KomutAraci.ArduinoCli, false, false)]
    public void KodlamaPolitikasi(KomutAraci arac, bool oem, bool utf8)
    {
        Assert.Equal(oem, KomutPolitikasi.OemKodlama(arac));
        Assert.Equal(utf8, KomutPolitikasi.Utf8Kodlama(arac));
    }

    [Theory]
    [InlineData(KomutAraci.MsiKur, 3010)]
    [InlineData(KomutAraci.MsiKaldir, 3010)]
    [InlineData(KomutAraci.Nsis, 1641)]
    public void WindowsOnarimYolundaYenidenBaslatmaBilgisiLoglanmaz(KomutAraci arac, int kod)
    {
        var loglar = new List<string>();
        var istek = new KomutIstegi(arac, "arac.exe", "/qn");
        var sonuc = KomutPolitikasi.Uygula(istek, new KomutSonucu(kod, "", ""), loglar.Add);
        Assert.True(sonuc.YenidenBaslat);
        Assert.Empty(loglar);
    }

    [Fact]
    public void UygulaCiktiyiLoglaDurumunaGoreStderrVeBilgiYonetir()
    {
        var loglar = new List<string>();
        var msi1605 = KomutPolitikasi.Uygula(
            new KomutIstegi(KomutAraci.MsiKaldir, "msiexec.exe", "/x {id}"),
            new KomutSonucu(1605, "", ""), loglar.Add);
        Assert.False(msi1605.YenidenBaslat);
        Assert.Equal(new[] { "MSI zaten kaldırılmış." }, loglar);

        // CiktiyiLogla=true (WindowsOnarim) hata iletisine stderr eklemez.
        var msiHata = Assert.Throws<InvalidOperationException>(() => KomutPolitikasi.Uygula(
            new KomutIstegi(KomutAraci.MsiKur, "msiexec.exe", "/i a.msi"),
            new KomutSonucu(1603, "", "çok satırlı\nstderr"), _ => { }));
        Assert.Equal("msiexec başarısız. Çıkış kodu 1603", msiHata.Message);

        // CiktiyiLogla=false (UzakDestek) hata iletisinde stderr taşır.
        var psHata = Assert.Throws<InvalidOperationException>(() => KomutPolitikasi.Uygula(
            new KomutIstegi(KomutAraci.PowerShell, "powershell.exe", "-EncodedCommand x") { CiktiyiLogla = false },
            new KomutSonucu(1, "", "yetki yok"), _ => { }));
        Assert.Equal("Çıkış 1 • yetki yok", psHata.Message);
    }

    private sealed class SahteKomut : IKomut
    {
        private readonly Func<KomutIstegi, KomutSonucu> calistir;
        public KomutIstegi SonIstek { get; private set; }
        public SahteKomut(Func<KomutIstegi, KomutSonucu> calistir) => this.calistir = calistir;
        public KomutSonucu HamCalistir(KomutIstegi istek) { SonIstek = istek; return calistir(istek); }
        public KomutSonucu Calistir(KomutIstegi istek) => KomutPolitikasi.Uygula(istek, HamCalistir(istek), null);
    }

    [Fact]
    public void SahiplenBasariliYoldaStderrLoglamaz()
    {
        var loglar = new List<string>();
        var sahte = new SahteKomut(_ => new KomutSonucu(0, "SUCCESS", "uyarı"));
        KomutPolitikasi.Sahiplen(sahte, ad => @"C:\Windows\System32\" + ad, @"C:\ProgramData\KartOnar", loglar.Add);
        Assert.False(sahte.SonIstek.CiktiyiLogla);
        Assert.Equal(TimeSpan.FromSeconds(60), sahte.SonIstek.SureSiniri);
        Assert.Equal("takeown /A /F \"C:\\ProgramData\\KartOnar\"", sahte.SonIstek.LogMetni);
        Assert.Empty(loglar);
    }

    [Theory]
    [InlineData("ERİŞİM ENGELLENDİ\r\n", true)]
    [InlineData("   ", false)]
    public void SahiplenCikisHatasindaYalnizDoluStderrLoglarVeYetkiHatasiFirlatir(string stderr, bool logBeklenir)
    {
        var loglar = new List<string>();
        var sahte = new SahteKomut(_ => new KomutSonucu(1, "", stderr));
        var hata = Assert.Throws<UnauthorizedAccessException>(() =>
            KomutPolitikasi.Sahiplen(sahte, ad => ad, @"C:\ProgramData\KartOnar", loglar.Add));
        Assert.Contains(@"C:\ProgramData\KartOnar", hata.Message);
        Assert.Equal(logBeklenir ? new[] { "ERİŞİM ENGELLENDİ" } : Array.Empty<string>(), loglar);
    }

    [Fact]
    public void SahiplenZamanAsimiVeEksikAraciYetkiHatasinaSarar()
    {
        var zamanAsimi = new SahteKomut(_ => throw new TimeoutException("60 sn"));
        var h1 = Assert.Throws<UnauthorizedAccessException>(() =>
            KomutPolitikasi.Sahiplen(zamanAsimi, ad => ad, @"C:\x", _ => { }));
        Assert.IsType<TimeoutException>(h1.InnerException);

        var eksik = new SahteKomut(_ => new KomutSonucu(0, "", ""));
        var h2 = Assert.Throws<UnauthorizedAccessException>(() =>
            KomutPolitikasi.Sahiplen(eksik, _ => throw new FileNotFoundException("yok"), @"C:\x", _ => { }));
        Assert.IsType<FileNotFoundException>(h2.InnerException);
    }

    [Fact]
    public void BitisVeZamanAsimiBicimiCagiranYolunaGoreKorunur()
    {
        var nsis = new KomutIstegi(KomutAraci.Nsis, @"C:\Program Files\Arduino IDE\Uninstall Arduino IDE.exe", "/S");
        Assert.Equal("NSIS çıkış 0 • 120 ms", KomutPolitikasi.BitisLogu(nsis, 0, 120));
        Assert.Equal("NSIS 30 dakika içinde tamamlanmadı.", KomutPolitikasi.ZamanAsimiMesaji(nsis));

        var pnp = new KomutIstegi(KomutAraci.Pnputil, @"C:\Windows\System32\pnputil.exe", "/add-driver x");
        Assert.Equal("pnputil çıkış 0 • 45 ms", KomutPolitikasi.BitisLogu(pnp, 0, 45));

        var ps = new KomutIstegi(KomutAraci.PowerShell, @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", "-EncodedCommand x")
        {
            CiktiyiLogla = false,
            SureSiniri = TimeSpan.FromMinutes(10)
        };
        Assert.Equal("powershell.exe • çıkış 0 • 42 ms", KomutPolitikasi.BitisLogu(ps, 0, 42));
        Assert.Equal("powershell.exe • çıkış alınamadı • 10 ms", KomutPolitikasi.BitisLogu(ps, null, 10));
        Assert.Equal("powershell.exe 10 dakika içinde tamamlanmadı.", KomutPolitikasi.ZamanAsimiMesaji(ps));

        var ozel = new KomutIstegi(KomutAraci.Varsayilan, "foo.exe", "") { Ad = "özel-araç" };
        Assert.Equal("özel-araç çıkış 0 • 5 ms", KomutPolitikasi.BitisLogu(ozel, 0, 5));
    }
}
