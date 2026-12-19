using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DeneyapOnar
{
    internal static partial class Konsol
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(uint pid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int tur);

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
                return TeshisSonucunuYaz(secim, oturum, Console.WriteLine);
            }
            catch (Exception hata)
            {
                return HataYaz(secim, hata, Yaz);
            }
        }
    }
}
