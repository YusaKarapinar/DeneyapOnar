using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using Xunit;

namespace KartOnar
{
    public class EgitmenBaglantisiTests
    {
        private sealed class Baglanti(int port, TcpState durum) : TcpConnectionInformation
        {
            public override IPEndPoint LocalEndPoint => new(IPAddress.Any, port);
            public override IPEndPoint RemoteEndPoint => new(IPAddress.Loopback, 22);
            public override TcpState State => durum;
        }

        [Fact]
        public void YalnizcaIlkBaglantiVeSonAyrilmaKaydedilir()
        {
            var liste = new List<TcpConnectionInformation>
            {
                new Baglanti(1234, TcpState.Established), new Baglanti(22, TcpState.TimeWait)
            };
            var izleyici = new EgitmenBaglantisi(liste.ToArray);
            var log = new List<string>();
            izleyici.Guncelle(true, log.Add);
            Assert.False(izleyici.Bagli);
            liste.Add(new Baglanti(22, TcpState.Established));
            liste.Add(new Baglanti(22, TcpState.Established));
            izleyici.Guncelle(true, log.Add);
            Assert.True(izleyici.Bagli);
            liste.RemoveAt(3);
            izleyici.Guncelle(true, log.Add);
            Assert.True(izleyici.Bagli);
            liste.Clear();
            izleyici.Guncelle(true, log.Add);
            Assert.False(izleyici.Bagli);
            Assert.Equal(new[] { "Eğitmen bağlandı", "Eğitmen ayrıldı" }, log);
        }

        [Fact]
        public void OkumaHatasiDurumuKorurDestekKapanincaOkumadanSifirlar()
        {
            int okuma = 0;
            var izleyici = new EgitmenBaglantisi(() => ++okuma == 1
                ? new[] { new Baglanti(22, TcpState.Established) }
                : throw new NetworkInformationException());
            var log = new List<string>();
            izleyici.Guncelle(true, log.Add);
            izleyici.Guncelle(true, log.Add);
            Assert.True(izleyici.Bagli);
            izleyici.Guncelle(false, log.Add);
            Assert.False(izleyici.Bagli);
            Assert.Equal(2, okuma);
            Assert.Equal(new[] { "Eğitmen bağlandı", "Eğitmen ayrıldı" }, log);
        }
    }
}
