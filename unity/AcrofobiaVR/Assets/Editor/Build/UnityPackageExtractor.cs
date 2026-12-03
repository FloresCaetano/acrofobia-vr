using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Acrofobia.Editor.Build
{
    /// <summary>
    /// Synchronous extractor for .unitypackage files (a gzipped tar with one folder per asset holding
    /// "pathname", "asset" and "asset.meta"). AssetDatabase.ImportPackage is asynchronous and does not
    /// finish inside a batch-mode method, so the builder unpacks the files itself.
    /// </summary>
    public static class UnityPackageExtractor
    {
        public static int Extract(string packageFile, string projectRoot)
        {
            var entries = ReadTar(packageFile);
            int written = 0;
            foreach (var pair in entries)
            {
                if (!pair.Key.EndsWith("/pathname")) continue;

                string folder = pair.Key[..^"pathname".Length];
                string assetPath = Encoding.UTF8.GetString(pair.Value).Split('\n')[0].Trim();
                string target = Path.Combine(projectRoot, assetPath);

                if (entries.TryGetValue(folder + "asset.meta", out byte[] meta))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target + ".meta", meta);
                }
                if (entries.TryGetValue(folder + "asset", out byte[] asset))
                {
                    File.WriteAllBytes(target, asset);
                    written++;
                }
                else
                {
                    Directory.CreateDirectory(target);
                }
            }
            return written;
        }

        private static Dictionary<string, byte[]> ReadTar(string packageFile)
        {
            var entries = new Dictionary<string, byte[]>();
            using var file = File.OpenRead(packageFile);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var tar = new MemoryStream();
            gzip.CopyTo(tar);
            byte[] data = tar.ToArray();

            int offset = 0;
            while (offset + 512 <= data.Length)
            {
                string name = ReadString(data, offset, 100);
                if (string.IsNullOrEmpty(name)) break;

                string prefix = ReadString(data, offset + 345, 155);
                if (!string.IsNullOrEmpty(prefix)) name = prefix + "/" + name;
                long size = System.Convert.ToInt64(ReadString(data, offset + 124, 12).Trim().TrimEnd('\0') is { Length: > 0 } octal ? octal : "0", 8);
                char type = (char)data[offset + 156];

                offset += 512;
                if (type == '0' || type == '\0')
                {
                    var content = new byte[size];
                    System.Array.Copy(data, offset, content, 0, size);
                    entries[name.TrimStart('.', '/')] = content;
                }
                offset += (int)((size + 511) / 512 * 512);
            }
            return entries;
        }

        private static string ReadString(byte[] data, int offset, int length)
        {
            int end = offset;
            while (end < offset + length && data[end] != 0) end++;
            return Encoding.UTF8.GetString(data, offset, end - offset);
        }
    }
}
