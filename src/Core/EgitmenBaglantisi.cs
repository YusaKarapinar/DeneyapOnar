using System;
using System.Linq;
using System.Net.NetworkInformation;

namespace KartOnar
{
    internal sealed class EgitmenBaglantisi
    {
        private readonly Func<TcpConnectionInformation[]> oku;
        public bool Bagli { get; private set; }

        public EgitmenBaglantisi(Func<TcpConnectionInformation[]> oku) => this.oku = oku;

        public void Guncelle(bool destekAcik, Action<string> kaydet)
        {
            bool bagli;
            try
            {
                bagli = destekAcik && oku().Any(c =>
                    c.LocalEndPoint.Port == UzakDestek.SshPortu && c.State == TcpState.Established);
            }
            catch (NetworkInformationException) { return; }

            if (bagli == Bagli) return;
            Bagli = bagli;
            kaydet(bagli ? GunlukSatiri.EgitmenBaglandi : GunlukSatiri.EgitmenAyrildi);
        }
    }
}
