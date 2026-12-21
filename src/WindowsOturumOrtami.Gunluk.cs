using System.IO;
using System.Text;
using System.Threading;

namespace KartOnar
{
    internal sealed partial class WindowsOturumOrtami
    {
        public void DosyayaEkle(string yol, string satir)
        {
            FileStream dosya;
            for (int deneme = 0; ; deneme++)
            {
                try
                {
                    dosya = new FileStream(yol, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    break;
                }
                catch (IOException hata) when (deneme < 10 &&
                    (hata.HResult == unchecked((int)0x80070020) || hata.HResult == unchecked((int)0x80070021)))
                {
                    Thread.Sleep(40);
                }
            }
            using (dosya)
            using (var yazici = new StreamWriter(dosya, Encoding.UTF8))
                yazici.Write(satir);
        }
    }
}
