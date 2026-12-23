using System;
using System.Diagnostics;
using System.IO.Ports;

namespace KartOnar
{
    internal static class SeriHat
    {
        /// <inheritdoc cref="KartDenemesi.SeriSoru"/>
        public static bool Sor(string port, string soru, string yanit, TimeSpan sinir)
        {
            using (var hat = new SerialPort(port, 115200)
            {
                // Arduino IDE'nin seri monitörü gibi. Dahili USB'li kartlar DTR olmadan yazmayabilir.
                DtrEnable = true,
                RtsEnable = true,
                ReadTimeout = 500,
                WriteTimeout = 500,
                NewLine = "\n"
            })
            {
                hat.Open();
                var gelen = "";
                var saat = Stopwatch.StartNew();
                while (saat.Elapsed < sinir)
                {
                    try
                    {
                        hat.Write(soru + "\n");
                        System.Threading.Thread.Sleep(300);
                        gelen += hat.ReadExisting();
                    }
                    catch (TimeoutException) { /* Kart henüz okumuyor. */ }
                    catch (InvalidOperationException hata)
                    { throw new System.IO.IOException(port + " kapandı.", hata); }
                    if (gelen.Contains(yanit)) return true;
                    // Kart sürekli yazıyorsa yalnız son bölüm tutulur.
                    if (gelen.Length > 8192) gelen = gelen.Substring(gelen.Length - 1024);
                }
                return false;
            }
        }
    }
}
