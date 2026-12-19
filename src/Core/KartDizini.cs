using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace DeneyapOnar
{
    // CLI farklı bir checksum görürse staging arşivini silip yeniden indirebilir.
    public sealed class KartDizini
    {
        public sealed class Uretici
        {
            public string name;
            public Platform[] platforms;
            public Arac[] tools;
        }
        public sealed class Arac
        {
            public Platform[] systems;
        }
        public sealed class Platform
        {
            public string architecture, version, checksum, archiveFileName;
        }
        public Uretici[] packages;

        public static Platform[] Araclar(Stream veri)
        {
            var dizin = (KartDizini)new DataContractJsonSerializer(typeof(KartDizini)).ReadObject(veri);
            return dizin.packages.SelectMany(u => u.tools ?? Array.Empty<Arac>())
                .SelectMany(a => a.systems ?? Array.Empty<Platform>()).ToArray();
        }

        public static void Dogrula(Stream veri, Paket paket)
        {
            var dizin = (KartDizini)new DataContractJsonSerializer(typeof(KartDizini)).ReadObject(veri);
            var platform = dizin.packages.Where(u => u.name == paket.id.Split(':')[0])
                .SelectMany(u => u.platforms ?? Array.Empty<Platform>())
                .SingleOrDefault(p => p.architecture == paket.id.Split(':')[1] && p.version == paket.version);
            if (platform == null || string.IsNullOrEmpty(paket.sha256) ||
                !string.Equals(platform.checksum, "SHA-256:" + paket.sha256, StringComparison.OrdinalIgnoreCase)
                || platform.archiveFileName != Path.GetFileName(new Uri(paket.url).AbsolutePath))
                throw new InvalidDataException("Kart dizini manifest ile uyuşmuyor: " + paket.id);
        }
    }
}
