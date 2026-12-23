using System;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;

namespace KartOnar
{
    internal static class SeriHat
    {
        // Bozuk sürücüde açma ve kapama süresiz bekleyebilir.
        private static readonly TimeSpan AcmaPayi = TimeSpan.FromSeconds(5);

        /// <inheritdoc cref="KartDenemesi.SeriSoru"/>
        public static bool Sor(string port, bool dtr, string soru, string yanit, TimeSpan sinir)
        {
            var konusma = Task.Run(() => Konus(port, dtr, soru, yanit, sinir));
            if (Task.WaitAny(new Task[] { konusma }, sinir + AcmaPayi) < 0) throw new IOException(port + " yanıt vermiyor.");
            return konusma.GetAwaiter().GetResult();
        }

        private static bool Konus(string port, bool dtr, string soru, string yanit, TimeSpan sinir)
        {
            var hat = new SerialPort(port, 115200)
            {
                // ESP32 kartlarda bu iki hat çipi sıfırlar ve yükleme kipine alır. Port kapanırken sırayla
                // değiştikleri için ikisi de kapalı kalır.
                DtrEnable = dtr,
                RtsEnable = false,
                ReadTimeout = 500,
                WriteTimeout = 500,
                NewLine = "\n"
            };
            try
            {
                hat.Open();
                var gelen = "";
                var saat = Stopwatch.StartNew();
                while (saat.Elapsed < sinir)
                {
                    try
                    {
                        hat.Write(soru + "\n");
                        Thread.Sleep(300);
                        gelen += hat.ReadExisting();
                    }
                    catch (TimeoutException) { /* Kart henüz okumuyor. */ }
                    if (gelen.Contains(yanit)) return true;
                    // Kart sürekli yazıyorsa yalnız son bölüm tutulur.
                    if (gelen.Length > 8192) gelen = gelen.Substring(gelen.Length - 1024);
                }
                return false;
            }
            // Kaybolan port bu hataları da verebilir.
            catch (Exception hata) when (hata is InvalidOperationException || hata is ArgumentException)
            { throw new IOException(port + " kapandı.", hata); }
            finally
            {
                // Kapanış hatası alınan yanıtı geçersiz kılmaz.
                try { hat.Dispose(); }
                catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException ||
                    hata is InvalidOperationException)
                { }
            }
        }
    }
}
