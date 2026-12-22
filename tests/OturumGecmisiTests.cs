using System;
using System.IO;
using KartOnar;
using Xunit;

public class OturumGecmisiTests : IDisposable
{
    private readonly string kok = Path.Combine(Path.GetTempPath(), "KartOnar-Gecmis-" + Guid.NewGuid().ToString("N"));

    public OturumGecmisiTests() => Directory.CreateDirectory(kok);

    public void Dispose()
    {
        if (Directory.Exists(kok)) Directory.Delete(kok, true);
    }

    [Fact]
    public void GecmisOturumlariListelerVeMevcutOturumuAtlar()
    {
        var simdi = new DateTime(2026, 12, 22, 17, 0, 0);
        var eskiYol = Path.Combine(kok, Oturum.LogAdi(new DateTime(2026, 12, 19, 14, 5, 0)));
        var bugunYol = Path.Combine(kok, Oturum.LogAdi(new DateTime(2026, 12, 22, 16, 26, 0)));
        var mevcutYol = Path.Combine(kok, Oturum.LogAdi(simdi));

        File.WriteAllText(eskiYol, string.Join("\n",
            "2026-12-19T14:05:00 Arduino IDE | Hata | Bulunamadı",
            "2026-12-19T14:05:01 CP210x | Hata | Eksik",
            "2026-12-19T14:09:00 İndiriliyor https://ornek.test/ide.exe",
            "2026-12-19T14:14:00 Arduino IDE | Tamam | Kurulu",
            "2026-12-19T14:14:01 CP210x | Tamam | Kurulu"));

        File.WriteAllText(bugunYol, string.Join("\n",
            "2026-12-22T16:26:00 deneyap:esp32 | Hata | Eksik",
            "2026-12-22T16:30:00 Uzak destek açıldı."));

        File.WriteAllText(mevcutYol, "2026-12-22T17:00:00 Arduino IDE | Tamam | Kurulu");
        File.WriteAllText(Path.Combine(kok, "tunel.log"), "oturum logu degil");

        var liste = OturumGecmisi.Listele(kok, haricYol: mevcutYol);
        Assert.Equal(2, liste.Count);

        Assert.Equal("Bugün 16:26", liste[0].TarihEtiketi(simdi));
        Assert.Equal(AdimDurumu.Hata, liste[0].Durum);
        Assert.Equal("1 sorun · uzak destek açıldı", liste[0].AltBaslik);
        Assert.Equal("4 dk", liste[0].SureMetni);

        Assert.Equal("19 Aralık 14:05", liste[1].TarihEtiketi(simdi));
        Assert.Equal(AdimDurumu.Tamam, liste[1].Durum);
        Assert.True(liste[1].Onarildi);
        Assert.Equal("2 sorun onarıldı · her şey hazır", liste[1].AltBaslik);
        Assert.Equal("9 dk", liste[1].SureMetni);
    }

    [Fact]
    public void OturumOzetiVeTeknikDetayiOkunur()
    {
        var ham = string.Join("\n",
            "2026-12-22T16:26:00 Arduino IDE | Tamam | Kurulu",
            "2026-12-22T16:26:05 " + GunlukSatiri.EgitmenBaglandi,
            "2026-12-22T16:27:00 " + GunlukSatiri.EgitmenAyrildi,
            "2026-12-22T16:28:00 " + GunlukSatiri.EgitmenBaglandi);

        var ozet = OturumGecmisi.OzetMetni(ham);
        Assert.Contains("Eğitmen 2 kez bağlandı", ozet);
        var teknik = TeknikGunluk.Ayristir(ham);
        Assert.Equal(4, teknik.Count);
    }
}
