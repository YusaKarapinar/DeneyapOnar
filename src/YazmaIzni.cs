using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DeneyapOnar
{
    internal static class YazmaIzni
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Vekil
        {
            public IntPtr Diger;
            public int Islem, Bicim, Tur;
            public IntPtr Sid;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        // Atölyedeki yerel Windows hesapları içindir. Etki alanı grup üyelikleri ayrıca doğrulanmalıdır.
        private static extern uint GetEffectiveRightsFromAcl(byte[] acl, ref Vekil vekil, out uint haklar);

        public static void Dogrula(string yol, string sid)
        {
            FileSystemSecurity guvenlik = Directory.Exists(yol)
                ? (FileSystemSecurity)Directory.GetAccessControl(yol) : File.GetAccessControl(yol);
            var tanim = new RawSecurityDescriptor(guvenlik.GetSecurityDescriptorBinaryForm(), 0);
            var acl = tanim.DiscretionaryAcl;
            if (acl == null) throw new UnauthorizedAccessException("ACL bulunamadı: " + yol);
            var veri = new byte[acl.BinaryLength];
            acl.GetBinaryForm(veri, 0);
            var hesap = new SecurityIdentifier(sid);
            var kimlik = new byte[hesap.BinaryLength];
            hesap.GetBinaryForm(kimlik, 0);
            var sabit = GCHandle.Alloc(kimlik, GCHandleType.Pinned);
            try
            {
                var vekil = new Vekil { Tur = 1, Sid = sabit.AddrOfPinnedObject() };
                var hata = GetEffectiveRightsFromAcl(veri, ref vekil, out var haklar);
                var gerekli = (uint)(FileSystemRights.ReadData | FileSystemRights.WriteData);
                if (hata != 0 || (haklar & gerekli) != gerekli)
                    throw new UnauthorizedAccessException($"Öğrencinin yazma izni doğrulanamadı ({hata}): {yol}");
            }
            finally { sabit.Free(); }
        }
    }
}
