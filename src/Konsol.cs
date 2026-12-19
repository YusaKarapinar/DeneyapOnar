using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace DeneyapOnar
{
    internal static class Konsol
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(uint pid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int tur);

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

        public static int Calistir(string[] args)
        {
            var handle = GetStdHandle(-11);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1)) AttachConsole(uint.MaxValue);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            var secim = Secenekler.Oku(args);
            var oturum = new Oturum(new WindowsOturumOrtami(), logHatasi: Console.Error.WriteLine);
            void Yaz(string satir) { Console.WriteLine(satir); oturum.Kaydet(satir); }

            try
            {
                if (secim == null)
                {
                    Console.WriteLine("Kullanım: --teshis [--json] | --onar <port|arduino-ide|deneyap:esp32|arduino:avr|CP210x|CH340|hepsi> [--zorla] | --uzak-destek ac|kapat|durum | --bildir");
                    return 2;
                }
                oturum.CalismaDiziniHazirla(secim.Yazan, yeniLogDosyasi: true, uyari: Console.Error.WriteLine);
                oturum.Kaydet($"{Environment.MachineName} " + string.Join(" ", args));
                if (secim.Islem == "--uzak-destek")
                {
                    var destek = new UzakDestek(Yaz);
                    if (secim.Hedef == "ac") destek.Ac();
                    if (secim.Hedef == "kapat")
                    {
                        Yaz("Uyarı: SSH kapatılıyor. Mevcut SSH bağlantınız kesilecek.");
                        destek.Kapat();
                    }
                    var durum = DestekDurumu.Oku();
                    Yaz(durum.Metin);
                    return destek.YenidenBaslat || durum.Acik && (durum.Bitis == null || durum.Bitis <= DateTime.Now) ||
                        (secim.Hedef == "ac" && !durum.Acik) || (secim.Hedef == "kapat" && durum.Acik) ? 1 : 0;
                }

                var teshis = oturum.Tara();
                if (secim.Islem == "--bildir")
                {
                    // Link yalnız yazdırılır; SSH oturumunda tarayıcı açmak anlamsızdır.
                    // Hazırlık başarısızsa (LogYolu null) log dizinine güvenilmez; yalnız oturum belleği kullanılır.
                    var bilgi = Bildir.Topla(teshis, oturum.LogMetni, oturum.LogYolu);
                    Console.WriteLine(SorunBildirimi.Url(bilgi));
                    oturum.Kaydet("Sorun bildirimi linki üretildi.");
                    return 0;
                }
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
                        CancellationToken.None, mesaj: Console.WriteLine);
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
            catch (Exception hata)
            {
                var mesaj = secim?.Json == true ? Json(new[] { new Satir { id = "hata", durum = "Hata", mesaj = hata.Message } }) : "Hata: " + hata.Message;
                Console.WriteLine(mesaj);
                oturum.Kaydet(mesaj);
                return secim == null ? 2 : 1;
            }
        }
    }
}
