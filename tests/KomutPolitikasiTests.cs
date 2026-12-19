using System;
using DeneyapOnar;
using Xunit;

public class KomutPolitikasiTests
{
    [Theory]
    [InlineData(KomutAraci.MsiKur, 0, false, false)]
    [InlineData(KomutAraci.MsiKur, 3010, true, true)]
    [InlineData(KomutAraci.MsiKur, 1641, true, true)]
    [InlineData(KomutAraci.MsiKaldir, 0, false, false)]
    [InlineData(KomutAraci.MsiKaldir, 1605, false, true)]
    [InlineData(KomutAraci.MsiKaldir, 3010, true, true)]
    [InlineData(KomutAraci.MsiKaldir, 1641, true, true)]
    [InlineData(KomutAraci.Nsis, 0, false, false)]
    [InlineData(KomutAraci.Nsis, 3010, true, true)]
    [InlineData(KomutAraci.Nsis, 1641, true, true)]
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
        if (yenidenBaslat) Assert.Contains("yeniden başlat", karar.Bilgi, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(KomutAraci.MsiKur, 1618, "başka bir kurulum")]
    [InlineData(KomutAraci.MsiKur, 1603, "1603")]
    [InlineData(KomutAraci.MsiKaldir, 1618, "başka bir kurulum")]
    [InlineData(KomutAraci.MsiKaldir, 1603, "1603")]
    [InlineData(KomutAraci.Nsis, 1, "NSIS")]
    [InlineData(KomutAraci.Nsis, 2, "2")]
    [InlineData(KomutAraci.Pnputil, 1, "pnputil")]
    [InlineData(KomutAraci.Pnputil, 1641, "1641")]
    [InlineData(KomutAraci.Pnputil, -536870353, "-536870353")]
    [InlineData(KomutAraci.ArduinoCli, 1, "arduino-cli")]
    [InlineData(KomutAraci.ArduinoCli, 3010, "3010")]
    [InlineData(KomutAraci.ArduinoCli, 1641, "1641")]
    [InlineData(KomutAraci.PowerShell, 1072, "yeniden başlatılmalı")]
    [InlineData(KomutAraci.PowerShell, 1, "powershell")]
    [InlineData(KomutAraci.Expand, 5, "expand")]
    [InlineData(KomutAraci.Netsh, 1, "netsh")]
    [InlineData(KomutAraci.Takeown, 1, "takeown")]
    [InlineData(KomutAraci.Varsayilan, 2, "2")]
    public void HataKodlariFirlatir(KomutAraci arac, int kod, string beklenen)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => KomutPolitikasi.Degerlendir(arac, kod));
        Assert.Contains(beklenen, hata.Message);
    }

    [Fact]
    public void HataMesajiStderrDetayiniTasir()
    {
        var hata = Assert.Throws<InvalidOperationException>(() =>
            KomutPolitikasi.Degerlendir(KomutAraci.PowerShell, 1, "  erişim engellendi\r\n"));
        Assert.Contains("erişim engellendi", hata.Message);
    }

    [Fact]
    public void PowerShell1072BekleyenKurulumMesajiniVerir()
    {
        var hata = Assert.Throws<InvalidOperationException>(() =>
            KomutPolitikasi.Degerlendir(KomutAraci.PowerShell, 1072, "detay"));
        Assert.Equal(DestekPlani.BekleyenKurulum, hata.Message);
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
}
