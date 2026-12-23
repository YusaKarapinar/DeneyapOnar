using System;
using System.Linq;
using KartOnar;
using Xunit;

public class TeknikGunlukTests
{
    [Fact]
    public void TeshisSatirlariTekAdimdaToplanirVeEtiketlenir()
    {
        var ham = string.Join("\n",
            "2026-12-22T16:26:00 Arduino IDE | Tamam | 2.3.4 kurulu",
            "2026-12-22T16:26:05 COM portu | Uyari | Kart takılı değil",
            "2026-12-22T16:26:14 deneyap:esp32 | Hata | Kurulum bulunamadı");

        var adimlar = TeknikGunluk.Ayristir(ham);
        var teshis = Assert.Single(adimlar);
        Assert.Equal("Teşhis · 3 kontrol", teshis.Baslik);
        Assert.Equal(AdimDurumu.Hata, teshis.Durum);
        Assert.True(teshis.VarsayilanAcik);
        Assert.Equal("14 sn", teshis.SureMetni);
        Assert.Equal(3, teshis.Detaylar.Count);
        Assert.Equal("TEŞHİS", teshis.Detaylar[0].EtiketMetni);
        Assert.Equal("UYARI", teshis.Detaylar[1].EtiketMetni);
        Assert.Equal("HATA", teshis.Detaylar[2].EtiketMetni);
        Assert.Contains("deneyap:esp32 | Hata", teshis.HamMetin);
    }

    [Fact]
    public void UzunBetikTekSatirAdlaGosterilirHamMetinKorunur()
    {
        var ham = string.Join("\n",
            @"2026-12-22T16:29:27 powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\ProgramData\KartOnar\tunel.ps1",
            "$ErrorActionPreference = 'Stop'",
            "function Baslat() {",
            "}",
            "2026-12-22T16:30:33 tunel.ps1 çıkış 1 • 66000 ms");

        var adimlar = TeknikGunluk.Ayristir(ham);
        var adim = Assert.Single(adimlar);
        Assert.Equal("tunel.ps1", adim.Baslik);
        Assert.Equal(AdimDurumu.Hata, adim.Durum);
        Assert.True(adim.VarsayilanAcik);
        Assert.Equal("1 dk", adim.SureMetni);
        Assert.Contains(adim.Detaylar, d => d.Etiket == GunlukEtiketi.Komut && d.Metin == "tunel.ps1" && d.Monospace);
        Assert.Contains(adim.Detaylar, d => d.Etiket == GunlukEtiketi.Hata && d.Metin.Contains("çıkış 1") && d.Metin.Contains("16:29:27 – 16:30:33"));
        Assert.DoesNotContain(adim.Detaylar, d => d.Metin.Contains("$ErrorActionPreference"));
        Assert.Contains("$ErrorActionPreference = 'Stop'", adim.HamMetin);
    }

    [Fact]
    public void ClixmlIlerlemeGurultusuTemizlenirAsilHataKorunur()
    {
        var clixml = "#< CLIXML\n<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">" +
            "<Obj S=\"progress\" RefId=\"0\"><PR N=\"Activity\">Hazirlaniyor</PR></Obj>" +
            "<S S=\"Error\">60 saniyede tunel adresi alinamadi._x000D__x000A_</S>" +
            "<S S=\"Error\">+ CategoryInfo : OperationStopped_x000D__x000A_</S></Objs>";

        var ayiklanan = GunlukKaydi.ClixmlAyikla(clixml);
        Assert.Equal("60 saniyede tunel adresi alinamadi.", ayiklanan);

        var yalnizIlerleme = "#< CLIXML<Objs><Obj S=\"progress\"><PR N=\"Activity\">Indiriliyor</PR></Obj></Objs>";
        Assert.Equal("", GunlukKaydi.ClixmlAyikla(yalnizIlerleme));
    }

    [Fact]
    public void EgitmenBaglantilariTeknikDetaydaAyriKalirVeHataliAdimAcikGelir()
    {
        var ham = string.Join("\n",
            "2026-12-22T16:31:00 İndiriliyor https://ornek.test/cloudflared.exe",
            "2026-12-22T16:31:31 SHA256 doğrulandı cloudflared.exe",
            "2026-12-22T16:36:00 " + GunlukSatiri.EgitmenBaglandi,
            "2026-12-22T16:38:00 " + GunlukSatiri.EgitmenAyrildi,
            "2026-12-22T16:40:00 " + GunlukSatiri.EgitmenBaglandi);

        var adimlar = TeknikGunluk.Ayristir(ham);
        Assert.Equal(5, adimlar.Count);
        Assert.All(adimlar, a => Assert.False(a.VarsayilanAcik));
        Assert.Equal(GunlukEtiketi.Indirme, adimlar[0].Detaylar[0].Etiket);
        Assert.Equal("İNDİRME", adimlar[0].Detaylar[0].EtiketMetni);
        Assert.Equal(3, adimlar.Count(a => a.Detaylar.Any(d => d.Etiket == GunlukEtiketi.Destek)));
    }

    [Fact]
    public void YeniKayittaYalnizDegisenAdimlarYenilenir()
    {
        const string bas = "2026-12-22T16:26:00 Arduino IDE | Tamam | 2.3.4 kurulu\n2026-12-22T16:29:27 pnputil /enum-drivers";
        const string ciktili = bas + "\nSürücü listesi";
        const string bitmis = ciktili + "\n2026-12-22T16:29:28 pnputil.exe • çıkış 0 • 900 ms";
        const string sonraki = bitmis + "\n2026-12-22T16:29:30 Uzak destek açılıyor…";
        int Ayni(string eski, string yeni) =>
            TeknikGunluk.AyniAdimSayisi(TeknikGunluk.Ayristir(eski), TeknikGunluk.Ayristir(yeni));

        Assert.Equal(0, Ayni("", bas));
        Assert.Equal(2, Ayni(bas, bas));
        // Süren komutun adımı büyür; önceki adım yerinde kalır.
        Assert.Equal(1, Ayni(bas, ciktili));
        Assert.Equal(1, Ayni(ciktili, bitmis));
        Assert.Equal(2, Ayni(bitmis, sonraki));
        // Yeni oturumun günlüğü eskisinin adımlarını devralmaz.
        Assert.Equal(0, Ayni(sonraki, "2026-12-22T17:00:00 pnputil /enum-drivers"));
    }
}
