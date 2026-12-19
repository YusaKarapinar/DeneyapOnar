using System;
using System.ComponentModel;
using System.IO;
using System.Security;

namespace DeneyapOnar
{
    internal static class TeshisOkuma
    {
        internal static bool OkumaHatasi(Exception hata) => hata is IOException ||
            hata is UnauthorizedAccessException || hata is SecurityException;

        // Yalnız isteğe bağlı teşhis kaynakları için. Bir kayıt diğerlerini gizlemesin.
        internal static T Dene<T>(Func<T> oku)
        {
            try { return oku(); }
            catch (Exception hata) when (OkumaHatasi(hata)) { return default; }
        }

        internal static bool Surec(Func<bool> oku)
        {
            try { return Dene(oku); }
            catch (Exception hata) when (hata is InvalidOperationException || hata is Win32Exception) { return false; }
        }
    }
}
