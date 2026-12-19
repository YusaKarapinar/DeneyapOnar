using System.Collections.Generic;
using System.IO;
using System.Text;
using DeneyapOnar;
using Xunit;

public class TeshisTests
{
    private readonly Manifest m = Manifest.Oku();

    [Fact]
    public void GomuluManifest()
    {
        Assert.Equal(7, m.packages.Length);
        Assert.Equal(5, m.boards.Length);
        foreach (var id in new[] { "arduino-ide", "arduino-cli", "Win32-OpenSSH", "arduino:avr", "deneyap:esp32" })
            Assert.Equal(64, m.Bul(id).sha256.Length);
        Assert.StartsWith("https://", m.Bul("deneyap:esp32").index);
        Assert.Equal("11.6.0", m.Bul("CP210x").version);
        Assert.Equal("4.0", m.Bul("CH340").version);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"abcd\"")]
    public void AciklamasizVeyaBozukHashReddedilir(string hash)
    {
        using var kaynak = new StreamReader(typeof(Manifest).Assembly.GetManifestResourceStream("manifest.json"));
        var json = kaynak.ReadToEnd().Replace("\"" + m.packages[0].sha256 + "\"", hash);
        using var veri = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Assert.Throws<InvalidDataException>(() => Manifest.Ayristir(veri));
    }

    [Theory]
    [InlineData("2.3.11", true)]
    [InlineData("2.3.11.0", true)]
    [InlineData("2.3.11.1", false)]
    [InlineData("2.3.1", false)]
    [InlineData("2.3.11-beta", false)]
    [InlineData(null, false)]
    public void Surum(string v, bool beklenen) => Assert.Equal(beklenen, IdeKontrol.Uyumlu(v, "2.3.11"));

    [Theory]
    [InlineData(@"USB\VID_303A&PID_8147&MI_00\1", "Deneyap Kart 1A v2")]
    [InlineData(@"USB\VID_303A&PID_1001", "Deneyap Kart 1A v2")]
    [InlineData(@"usb\vid_1a86&pid_7523\x", "Arduino Uno klon")]
    [InlineData(@"USB\VID_2341&PID_0043", "Arduino Uno R3")]
    [InlineData(@"USB\VID_2A03&PID_0043", "Arduino Uno R3")]
    public void KartKimligi(string id, string ad) => Assert.Equal(ad, Assert.Single(m.Eslesmeler(id)).name);

    [Theory]
    [InlineData(@"USB\VID_2341&PID_00430")]
    [InlineData(@"USB\VID_2341&PID_7523")]
    [InlineData(@"PCI\VID_2341&PID_0043")]
    public void YanlisEslesmeYok(string id) => Assert.Empty(m.Eslesmeler(id));

    private sealed class Sahte : ISistem
    {
        public bool Kurulu;
        public bool SurucuVar(string ad) => Kurulu && ad == "CP210x";
        public bool PaketVar(Paket paket) => Kurulu && paket.id == "arduino:avr";
        public IEnumerable<string> IdeSurumleri() => Kurulu ? new[] { "2.1.0" } : new string[0];
        public IEnumerable<Port> Portlar()
        {
            if (Kurulu) yield return new Port { Ad = "COM8", Kimlik = @"USB\VID_10C4&PID_EA60\abc" };
        }
    }

    [Fact]
    public void OrtakKimlikModeliKesinlestirmez()
    {
        var sonuc = new PortKontrol(new Sahte { Kurulu = true }, m).Calistir();
        Assert.Equal(Durum.Tamam, sonuc.Durum);
        Assert.Contains("COM8", sonuc.Mesaj);
        Assert.Contains("Deneyap Kart / Deneyap Kart 1A", sonuc.Mesaj);
    }

    [Fact]
    public void Eksikler()
    {
        var s = new Sahte();
        Assert.Equal(Durum.Hata, new PortKontrol(s, m).Calistir().Durum);
        Assert.Equal(Durum.Hata, new SurucuKontrol(s, "CH340").Calistir().Durum);
        Assert.Equal(Durum.Hata, new PaketKontrol(s, m.Bul("deneyap:esp32")).Calistir().Durum);
        Assert.Equal(Durum.Hata, new IdeKontrol(s, "2.3.11").Calistir().Durum);
    }

    [Fact]
    public void KuruluBilesenler()
    {
        var s = new Sahte { Kurulu = true };
        Assert.Equal(Durum.Tamam, new SurucuKontrol(s, "CP210x").Calistir().Durum);
        Assert.Equal(Durum.Tamam, new PaketKontrol(s, m.Bul("arduino:avr")).Calistir().Durum);
        Assert.Equal(Durum.Uyari, new IdeKontrol(s, "2.3.11").Calistir().Durum);
        Assert.Equal(Durum.Tamam, new IdeKontrol(s, "2.1.0").Calistir().Durum);
    }
}
