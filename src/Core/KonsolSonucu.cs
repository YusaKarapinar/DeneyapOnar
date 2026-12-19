using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace DeneyapOnar
{
    internal static partial class Konsol
    {
        internal static int KullanimYaz(Action<string> yaz)
        {
            yaz("Kullanım: --teshis [--json] | --onar <port|arduino-ide|deneyap:esp32|arduino:avr|CP210x|CH340|hepsi> [--zorla] | --uzak-destek ac|kapat|durum | --bildir");
            return 2;
        }

        [DataContract]
        public sealed class Satir
        {
            [DataMember] public string id, durum, mesaj;
        }

        private static string Json(Satir[] satirlar)
        {
            using (var akim = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Satir[])).WriteObject(akim, satirlar);
                return Encoding.UTF8.GetString(akim.ToArray());
            }
        }

        internal static int TeshisSonucunuYaz(Secenekler secim, Oturum oturum, Action<string> cikti)
        {
            void Yaz(string satir) { cikti(satir); oturum.Kaydet(satir); }
            var teshis = oturum.SonTeshis;
            try
            {
                bool hataVar = false;
                if (secim.Islem == "--onar" && teshis.Manifest != null)
                {
                    bool Onay(string soru)
                    {
                        if (!secim.Zorla) throw new InvalidOperationException("Süreç kapatma için onay gerekiyor. " + soru);
                        Yaz("--zorla • " + soru);
                        return true;
                    }
                    var onarim = oturum.Onar(secim.HedefSec(), Onay, etkilesimli: false,
                        CancellationToken.None, baslayanKontrol: adim => cikti(adim.KonsolSatiri),
                        mesaj: cikti, iptaliYay: true, indirme: durum => cikti(durum.Metin));
                    teshis = onarim.SonTeshis;
                    hataVar = onarim.HataVar || onarim.YenidenBaslat || onarim.Durduruldu;
                }
                var sonuc = teshis.Satirlar.Select(s => new Satir
                {
                    id = s.Kimlik,
                    durum = s.Sonuc.Durum.ToString(),
                    mesaj = s.Sonuc.Mesaj
                }).ToArray();
                if (secim.Json) Yaz(Json(sonuc));
                else foreach (var s in sonuc) Yaz($"{s.id} | {s.durum} | {s.mesaj}");
                return hataVar ? 1 : Secenekler.Cikis(secim, teshis.Satirlar.Select(s => s.Sonuc.Durum));
            }
            catch (OperationCanceledException hata)
            {
                return HataYaz(secim, hata, Yaz);
            }
        }

        private static int HataYaz(Secenekler secim, Exception hata, Action<string> yaz)
        {
            var mesaj = secim?.Json == true ? Json(new[] { new Satir { id = "hata", durum = "Hata", mesaj = hata.Message } }) : "Hata: " + hata.Message;
            yaz(mesaj);
            return secim == null ? 2 : 1;
        }
    }
}
