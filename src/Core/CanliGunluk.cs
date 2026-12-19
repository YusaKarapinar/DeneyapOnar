using System;
using System.Text;

namespace DeneyapOnar
{
    // Dosya G/Ç'si ve UI çağrıları bu kilidin dışında kalır.
    public sealed class CanliGunluk
    {
        private readonly StringBuilder metin = new StringBuilder();
        private int okunan;

        public void Ekle(string satir)
        {
            lock (metin) metin.AppendLine(satir);
        }

        public string Sonraki(int sinir)
        {
            if (sinir < 2) throw new ArgumentOutOfRangeException(nameof(sinir));
            lock (metin)
            {
                int adet = Math.Min(sinir, metin.Length - okunan);
                if (adet == 0) return "";
                // RichTextBox'a ayrı çağrılarda yarım karakter veya CR/LF göndermeyelim.
                char son = metin[okunan + adet - 1];
                if (okunan + adet < metin.Length && (char.IsHighSurrogate(son) || son == '\r')) adet--;
                var parca = metin.ToString(okunan, adet);
                okunan += adet;
                return parca;
            }
        }

        public override string ToString()
        {
            lock (metin) return metin.ToString();
        }
    }
}
