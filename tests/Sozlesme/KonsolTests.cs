using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DeneyapOnar;
using Xunit;

public class KonsolTests
{
    [Fact]
    public void SistemBilgisiYokkenTemelSatirKorunur()
    {
        var satir = new TeshisSatiri("Sistem", new Sonuc(Durum.Bilgi, "Bilinmiyor"), kimlik: "sistem");
        var sonuc = Assert.Single(Konsol.TeshisSatirlari(new TeshisSonucu([satir], null, null, null)));
        Assert.Equal("sistem", sonuc.id);
        Assert.Equal("Bilinmiyor", sonuc.mesaj);
        Assert.Null(sonuc.build);
    }

    [Theory]
    [InlineData("tamam", "--teshis")]
    [InlineData("port-hata", "--teshis")]
    [InlineData("json", "--teshis --json")]
    [InlineData("ch340", "--onar CH340")]
    [InlineData("kartsiz", "--onar hepsi")]
    [InlineData("sid-once", "--onar hepsi")]
    [InlineData("sid-adim", "--onar hepsi")]
    [InlineData("iptal", "--onar hepsi")]
    [InlineData("yeniden-baslat", "--onar hepsi")]
    [InlineData("kullanim", "--onar yok")]
    public void CikisVeStdout(string ad, string komut)
    {
        using var ortam = new OturumTests.SahteOrtam();
        var sistem = ortam.Sistem;
        sistem.KuruluPaketler.UnionWith(["deneyap:esp32", "arduino:avr"]);
        sistem.KuruluSuruculer.Add("CP210x");
        if (komut.StartsWith("--teshis")) sistem.KuruluSuruculer.Add("CH340");
        if (ad != "port-hata" && ad != "kartsiz")
            sistem.Aygitlar = [new Port { Kimlik = @"USB\VID_2341&PID_0043", Ad = "COM4", Kod = 0 }];

        var secim = Secenekler.Oku(komut.Split(' '));
        var oturum = new Oturum(ortam);
        using var stdout = new StringWriter();
        int kod;
        if (secim == null) kod = Konsol.KullanimYaz(stdout.WriteLine);
        else
        {
            oturum.CalismaDiziniHazirla(secim.Yazan, yeniLogDosyasi: true);
            oturum.Tara();
            void Degistir() => ortam.Profil = new Profil("yeni", "S-2", "/yeni");
            if (ad == "sid-once") Degistir();
            if (ad == "sid-adim") sistem.OnarimSonrasi = _ => Degistir();
            if (ad == "iptal") sistem.OnarimSonrasi = _ => throw new OperationCanceledException("İptal edildi.");
            if (ad == "yeniden-baslat") sistem.PnpKodu = 3010;
            kod = Konsol.TeshisSonucunuYaz(secim, oturum, stdout.WriteLine);
        }

        var metin = stdout.ToString().Replace(sistem.KorumaliKok, "<kök>").Replace(Path.DirectorySeparatorChar, '/');
        metin = Regex.Replace(metin, @"<kök>/surucu/[a-f0-9]{32}", "<kök>/surucu/<id>");
        metin = Regex.Replace(metin, @" • [0-9]+ ms(?=\r?\n)", " • <süre> ms");
        Karsilastir(ad, $"Çıkış: {kod}\n{metin}".ReplaceLineEndings("\n"));
    }

    private static void Karsilastir(string ad, string sonuc, [CallerFilePath] string kaynak = "")
    {
        var dosya = ad + ".txt";
        if (Environment.GetEnvironmentVariable("GOLDEN_GUNCELLE") == "1")
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(kaynak), "golden", dosya), sonuc);
            return;
        }
        var yol = Path.Combine(AppContext.BaseDirectory, "Sozlesme", "golden", dosya);
        Assert.Equal(File.ReadAllText(yol).ReplaceLineEndings("\n"), sonuc);
    }
}
