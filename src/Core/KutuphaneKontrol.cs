using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace KartOnar
{
    public sealed class KutuphaneKontrol : IKontrol
    {
        private readonly Func<string[]> eksikleriBul;
        public KontrolBolumu Bolum => KontrolBolumu.Kurulum;
        private readonly bool cevrimdisi;
        public bool Onarilabilir { get; }
        public string Kimlik => "kutuphaneler";
        public string Ad => "Atölye kütüphaneleri";

        public KutuphaneKontrol(bool cevrimdisi, Func<string[]> eksikleriBul, bool yoneticiyeDonuldu = false)
        {
            this.cevrimdisi = cevrimdisi;
            Onarilabilir = !cevrimdisi && !yoneticiyeDonuldu;
            this.eksikleriBul = eksikleriBul;
        }

        public Sonuc Calistir()
        {
            if (cevrimdisi) return new Sonuc(Durum.Bilgi, "Çevrimdışı kipte kütüphane onarımı desteklenmiyor.");
            if (!Onarilabilir) return new Sonuc(Durum.Uyari, "Kütüphaneler için hedef oturum belirlenemedi.");
            var eksikler = eksikleriBul();
            return eksikler.Length == 0 ? new Sonuc(Durum.Tamam, "Atölye kütüphaneleri kurulu.")
                : new Sonuc(Durum.Hata, "Eksik: " + string.Join(", ", eksikler));
        }

        public void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim) =>
            motor.KutuphaneleriOnar(iptal, adim);

        [DataContract]
        private sealed class Liste
        {
            [DataMember(IsRequired = true)] public Kayit[] installed_libraries { get; set; }
        }

        [DataContract]
        private sealed class Kayit
        {
            [DataMember] public Kutuphane library { get; set; }
        }

        [DataContract]
        private sealed class Kutuphane
        {
            [DataMember] public string name { get; set; }
            [DataMember] public string location { get; set; }
        }

        internal static string[] Eksikler(string[] hedef, string json)
        {
            using (var akim = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var liste = (Liste)new DataContractJsonSerializer(typeof(Liste)).ReadObject(akim);
                var kurulu = (liste.installed_libraries ?? Array.Empty<Kayit>())
                    .Where(x => x.library.location == "user").Select(x => x.library.name);
                return hedef.Except(kurulu, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
    }
}
