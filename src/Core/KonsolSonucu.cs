using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace KartOnar
{
    internal static partial class Konsol
    {
        internal static int KullanimYaz(Action<string> yaz)
        {
            yaz($"Kullanım: --teshis [--json] | --onar <{Kontroller.HedefListesiMetni}> [--zorla] [--json] | --uzak-destek ac [--protokol auto|http2]|kapat|durum | --bildir | --logu-gonder | --surum | --guncelle [--kontrol] [--on-surum]");
            return 2;
        }

        [DataContract]
        public sealed class Satir
        {
            [DataMember] public string id, durum, mesaj;
            [DataMember(EmitDefaultValue = false)] public string windows;
            [DataMember(EmitDefaultValue = false)] public int? build, sac;
            [DataMember(EmitDefaultValue = false)] public long? ramToplamMb, ramBosMb;
        }

        [DataContract]
        private sealed class Ilerleme
        {
            [DataMember] public string tur = "ilerleme";
            [DataMember] public int adim, toplam;
            [DataMember] public string hedef, faz;
            [DataMember] public long? inenBayt, toplamBayt, kalanSn;
            [DataMember] public int? yuzde;
            [DataMember] public double? hizBaytSn, gecenSn;
        }

        private static string SonucJson(Secenekler secim, Satir[] satirlar) =>
            secim.Islem == "--onar" ? "{\"tur\":\"sonuc\",\"satirlar\":" + Json(satirlar) + "}" : Json(satirlar);

        private static string Json<T>(T satirlar)
        {
            using (var akim = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(akim, satirlar);
                return Encoding.UTF8.GetString(akim.ToArray());
            }
        }

        internal static Satir[] TeshisSatirlari(TeshisSonucu teshis)
        {
            var sonuc = teshis.Satirlar.Select(s => new Satir
            {
                id = s.Kimlik,
                durum = s.Sonuc.Durum.ToString(),
                mesaj = s.Sonuc.Mesaj
            }).ToArray();
            var bilgi = teshis.Sistem;
            var sistem = sonuc.FirstOrDefault(s => s.id == "sistem");
            if (sistem != null && bilgi != null)
            {
                sistem.windows = bilgi.WindowsAd;
                sistem.build = bilgi.WindowsBuild;
                sistem.sac = (int)bilgi.Sac;
                sistem.ramToplamMb = bilgi.RamToplamMb;
                sistem.ramBosMb = bilgi.RamBosMb;
            }
            return sonuc;
        }

        internal static int DestekCalistir(Secenekler secim, DestekAkisi akis, Action<string> cikti, Action<string> yaz)
        {
            var yenidenBaslat = false;
            if (secim.Hedef != "durum")
            {
                var ac = secim.Hedef == "ac";
                if (!ac) yaz("Uyarı: SSH kapatılıyor. Mevcut SSH bağlantınız kesilecek.");
                try { yenidenBaslat = akis.Yurut(ac ? DestekIslemi.Ac : DestekIslemi.Kapat, secim.Protokol); }
                // Hatayı günlüğe akış yazdı.
                catch (Exception hata) { return HataYaz(secim, hata, cikti); }
            }
            var durum = akis.DurumOku();
            var simdi = DateTime.Now;
            yaz(durum.Metin(simdi));
            return durum.CikisKodu(secim.Hedef, yenidenBaslat, simdi);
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
                        if (secim.Json) oturum.Kaydet("--zorla • " + soru);
                        else Yaz("--zorla • " + soru);
                        return true;
                    }
                    var esik = new KonsolEsigi();
                    OnarimAdimi etkin = default;
                    TimeSpan sonKalpAtisi = default;
                    void Bildir(string faz, IndirmeDurumu? durum = null, TimeSpan? sure = null)
                    {
                        cikti(Json(new Ilerleme
                        {
                            adim = etkin.Sira,
                            toplam = etkin.Toplam,
                            hedef = etkin.Ad,
                            faz = faz,
                            inenBayt = durum?.Alinan,
                            toplamBayt = durum?.Toplam,
                            yuzde = durum?.Yuzde,
                            hizBaytSn = durum?.Hiz,
                            kalanSn = durum?.KalanSn,
                            gecenSn = (durum?.Gecen ?? sure)?.TotalSeconds
                        }));
                    }
                    var onarim = oturum.Onar(secim.HedefSec(), Onay, etkilesimli: false,
                        CancellationToken.None, baslayanKontrol: adim =>
                        {
                            etkin = adim;
                            esik = new KonsolEsigi();
                            sonKalpAtisi = TimeSpan.Zero;
                            if (secim.Json) Bildir("hazirlaniyor");
                            else cikti(adim.KonsolSatiri);
                        },
                        mesaj: secim.Json ? null : cikti, iptaliYay: true, indirme: durum =>
                        {
                            if (secim.Json) Bildir("indiriliyor", durum);
                            else if (esik.Yaz(durum)) cikti(durum.Metin);
                        },
                        kalpAtisi: sure =>
                        {
                            if (secim.Json) Bildir("kuruluyor", sure: sure);
                            else
                            {
                                if (sure < sonKalpAtisi) sonKalpAtisi = TimeSpan.Zero;
                                if ((sure - sonKalpAtisi).TotalSeconds < 5) return;
                                sonKalpAtisi = sure;
                                cikti(etkin.KonsolSatiri + " · " + IlerlemeHesabi.GecenMetni(sure));
                            }
                        });
                    teshis = onarim.SonTeshis;
                    hataVar = onarim.HataVar || onarim.YenidenBaslat || onarim.Durduruldu;
                }
                var sonuc = TeshisSatirlari(teshis);
                if (secim.Json) Yaz(SonucJson(secim, sonuc));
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
            var mesaj = secim?.Json == true ? SonucJson(secim, new[] { new Satir { id = "hata", durum = "Hata", mesaj = hata.Message } }) : "Hata: " + hata.Message;
            yaz(mesaj);
            return secim == null ? 2 : 1;
        }
    }
}
