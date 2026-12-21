using System;
using System.Collections.Generic;
using System.IO;
using KartOnar;
using Xunit;

public class SurecKapatmaTests
{
    private sealed class Surec(int pid, bool pencere = false) : IKapatilacakSurec
    {
        public string Ad => "Arduino IDE";
        public int Pid => pid;
        public bool PenceresiVar => pencere;
        public bool Cikti { get; set; }
        public bool KapanDendi, Olduruldu, Birakildi, Diren;
        public Action Kapanirken;
        public List<int> Beklemeler = [];
        public void KapanDe()
        {
            Assert.True(PenceresiVar);
            KapanDendi = true;
            Kapanirken?.Invoke();
        }
        public bool Bekle(int ms)
        {
            Beklemeler.Add(ms);
            return Cikti;
        }
        public bool Oldur()
        {
            Assert.False(Cikti);
            Olduruldu = true;
            Cikti = !Diren;
            return true;
        }
        public void Dispose() => Birakildi = true;
    }

    private readonly List<string> sorular = [], gunluk = [];
    private void Kapat(Func<int, bool> onay, params Surec[] grup) =>
        SurecKapatma.Kapat(grup, "Neden", soru =>
        {
            sorular.Add(soru);
            return onay(sorular.Count);
        }, gunluk.Add);

    [Fact]
    public void AltSurecOnceGelseDePencereGrubuKapatir()
    {
        var alt = new Surec(1);
        var ana = new Surec(2, true);
        ana.Kapanirken = () => alt.Cikti = ana.Cikti = true;
        Kapat(_ => true, alt, ana);
        Assert.Equal("Neden\nArduino IDE (2 süreç) kapatılsın mı? Önce çalışmalarınızı kaydedin.", Assert.Single(sorular));
        Assert.True(ana.KapanDendi && ana.Birakildi && alt.Birakildi);
        Assert.False(alt.Olduruldu || ana.Olduruldu);
    }

    [Fact]
    public void RetGrubaDokunmaz()
    {
        var ana = new Surec(1, true);
        var alt = new Surec(2);
        Assert.Throws<OperationCanceledException>(() => Kapat(_ => false, alt, ana));
        Assert.False(ana.KapanDendi || ana.Olduruldu || alt.Olduruldu);
        Assert.True(ana.Birakildi && alt.Birakildi);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OrtakSureDoluncaYalnizKalanlarIcinBirKezSorulur(bool kabul)
    {
        var alt = new Surec(1);
        var ana = new Surec(2, true);
        var diger = new Surec(3, true);
        ana.Kapanirken = () => ana.Cikti = true;
        void Dene() => Kapat(n => n == 1 || kabul, alt, ana, diger);
        if (kabul) Dene();
        else Assert.Throws<OperationCanceledException>(Dene);
        Assert.True(ana.KapanDendi && diger.KapanDendi);
        Assert.InRange(alt.Beklemeler[0], 9000, 10000);
        Assert.Equal(2, sorular.Count);
        Assert.StartsWith("Arduino IDE (2 süreç) hâlâ açık.", sorular[1]);
        Assert.False(ana.Olduruldu);
        Assert.Equal(kabul, alt.Olduruldu);
        Assert.Equal(kabul, diger.Olduruldu);
        Assert.Equal(kabul ? 1 : 0, diger.Beklemeler.Count);
        if (kabul) Assert.Equal(5000, Assert.Single(diger.Beklemeler));
        Assert.Equal(kabul ? 3 : 1, gunluk.Count);
    }

    [Fact]
    public void PenceresizBeklemezVeSorudaCikarsaAtlanir()
    {
        var alt = new Surec(7);
        Kapat(n => { alt.Cikti = n == 2; return true; }, alt);
        Assert.Equal(2, sorular.Count);
        Assert.Contains("Arduino IDE (PID 7)", sorular[0]);
        Assert.Empty(alt.Beklemeler);
        Assert.False(alt.Olduruldu);
        Assert.Single(gunluk);
    }

    [Fact]
    public void CalisanYoksaSormaz()
    {
        Kapat(_ => false);
        Kapat(_ => false, new Surec(1) { Cikti = true });
        Assert.Empty(sorular);
    }

    [Fact]
    public void ZorlaKapanmayanHataVerir()
    {
        var alt = new Surec(7) { Diren = true };
        Assert.Throws<IOException>(() => Kapat(_ => true, alt));
        Assert.Equal(5000, Assert.Single(alt.Beklemeler));
        Assert.True(alt.Birakildi);
    }
}
