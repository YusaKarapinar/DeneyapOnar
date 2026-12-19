using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Runtime.Serialization;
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
            var dizin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DeneyapOnar", "logs");
            var yol = Path.Combine(dizin, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log");
            void Log(string satir)
            {
                try { File.AppendAllText(yol, satir + Environment.NewLine, Encoding.UTF8); }
                catch (Exception hata) { Console.Error.WriteLine("Log yazılamadı: " + hata.Message); }
            }
            void Yaz(string satir) { Console.WriteLine(satir); Log(satir); }

            try
            {
                Yollar.BaglantiEngelle(dizin);
                Directory.CreateDirectory(dizin);
                if (secim == null)
                {
                    Yaz("Kullanım: --teshis [--json] | --onar <port|arduino-ide|deneyap:esp32|arduino:avr|hepsi> [--zorla] | --uzak-destek ac|kapat|durum | --bildir");
                    return 2;
                }
                Log($"{DateTime.Now:s} {Environment.MachineName} " + string.Join(" ", args));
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

                var metin = new StringBuilder();
                var liste = Teshis.Tara(metin, out var profil, out var manifest);
                Log(metin.ToString());
                if (secim.Islem == "--bildir")
                {
                    // Link yalnız yazdırılır; SSH oturumunda tarayıcı açmak anlamsızdır.
                    var bilgi = Bildir.Topla(liste, profil, metin.ToString(), yol);
                    Console.WriteLine(SorunBildirimi.Url(bilgi));
                    Log("Sorun bildirimi linki üretildi.");
                    return 0;
                }
                bool hataVar = false;
                if (secim.Islem == "--onar" && manifest != null)
                {
                    bool Onay(string soru)
                    {
                        if (!secim.Zorla) throw new InvalidOperationException("Süreç kapatma için onay gerekiyor. " + soru);
                        Yaz("--zorla • " + soru);
                        return true;
                    }
                    var islem = new WindowsOnarim(profil, manifest, Onay, Yaz, CancellationToken.None, etkilesimli: false);
                    var sid = profil.Sid;
                    hataVar = secim.Onar(() => liste, kontrol =>
                    {
                        if (WindowsProfil.Bul(Log).Sid != sid) throw new OperationCanceledException("Hedef profil değişti.");
                        Onarim.Calistir(kontrol, islem, CancellationToken.None, Yaz);
                    }, () =>
                    {
                        liste = Teshis.Tara(metin.Clear(), out profil, out manifest);
                        Log(metin.ToString());
                        if (islem.YenidenBaslat) Yaz("Yeniden başlatma gerekli.");
                        return !islem.YenidenBaslat && profil?.Sid == sid && manifest != null;
                    }, Yaz);
                }
                var sonuc = liste.Select(s => new Satir { id = Secenekler.Kimlik(s.Kontrol, s.Ad),
                    durum = s.Sonuc.Durum.ToString(), mesaj = s.Sonuc.Mesaj }).ToArray();
                if (secim.Json) Yaz(Json(sonuc));
                else foreach (var s in sonuc) Yaz($"{s.id} | {s.durum} | {s.mesaj}");
                return hataVar ? 1 : Secenekler.Cikis(secim, liste.Select(s => s.Sonuc.Durum));
            }
            catch (Exception hata)
            {
                var mesaj = secim?.Json == true ? Json(new[] { new Satir { id = "hata", durum = "Hata", mesaj = hata.Message } }) : "Hata: " + hata.Message;
                Console.WriteLine(mesaj);
                Log(mesaj);
                return secim == null ? 2 : 1;
            }
        }
    }
}
