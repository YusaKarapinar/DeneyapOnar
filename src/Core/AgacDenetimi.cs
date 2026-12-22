using System;
using System.IO;

namespace KartOnar
{
    internal static class AgacDenetimi
    {
        /// <summary>
        /// Kökün ve bütün öğelerin denetimden geçmesini ister; okunamayan öğe güvenilmezdir.
        /// Denetim sürerken silinen öğe atlanır, örneğin önceki pencerenin biten gönderim işareti.
        /// </summary>
        /// <param name="oge">Yol ve dizin mi bilgisi.</param>
        public static bool Guvenilir(string kok, Func<string, bool, bool> oge)
        {
            try
            {
                if (!oge(kok, true)) return false;
                foreach (var dosya in Directory.EnumerateFiles(kok))
                    if (!Dene(dosya, oge) && !Kayboldu(dosya)) return false;
                foreach (var alt in Directory.EnumerateDirectories(kok))
                    if (!Guvenilir(alt, oge) && !Kayboldu(alt)) return false;
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        private static bool Dene(string dosya, Func<string, bool, bool> oge)
        {
            try { return oge(dosya, false); }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        // Öznitelik bağlantının kendisinden okunur; hedefi olmayan bağlantı kaybolmuş sayılmaz.
        private static bool Kayboldu(string yol)
        {
            try { File.GetAttributes(yol); return false; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }
    }
}
