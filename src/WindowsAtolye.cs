using System;
using System.IO;
using System.Security.Principal;

namespace KartOnar
{
    internal static class WindowsAtolye
    {
        public static readonly AtolyeDosyasi Dosya =
            new AtolyeDosyasi(Path.Combine(KorumaliDizin.Kok, "atolye.txt"), KorumaliDizin.Dogrula);

        public static string Hesap()
        {
            using (var kimlik = WindowsIdentity.GetCurrent()) return kimlik.Name;
        }

        public static string Duyuru(DateTimeOffset bitis) =>
            AtolyeDuyurusu.Olustur(Dosya.Oku(), Environment.MachineName, Hesap(), bitis);
    }
}
