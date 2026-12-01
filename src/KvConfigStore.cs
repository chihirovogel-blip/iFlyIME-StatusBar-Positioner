using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace IFlyImePositioner
{
    public sealed class KvEntry
    {
        public string Key { get; set; }
        public string Value { get; set; }
    }

    public sealed class PositionConfig
    {
        public string DataDir { get; set; }
        public bool FilesExist { get; set; }
        public bool BackupExists { get; set; }
        public bool HasLeft { get; set; }
        public bool HasTop { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public uint Crc32 { get; set; }
        public int RecordCount { get; set; }
        public List<KvEntry> Entries { get; set; }

        public PositionConfig()
        {
            Entries = new List<KvEntry>();
        }
    }

    /// <summary>
    /// Reads and updates iFlyIME's config.kv and config.crc files in %LocalLow%\iFly Info Tek\iFlyIME.
    /// </summary>
    public static class KvConfigStore
    {
        public const string KeyLeft = "Windows_Left";
        public const string KeyTop = "Windows_Top";
        public const string LegacyKeyLeft = "Windows Left";
        public const string LegacyKeyTop = "Windows Top";

        private static readonly byte[] RecordTrailer = new byte[] { 0xF8, 0x03, 0xCC, 0xFA, 0xB8, 0xF9, 0x01 };
        private static readonly Guid FolderIdLocalAppDataLow = new Guid("A520A1A4-1780-4FF6-BD18-167343C5AF16");

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

        public static string GetDefaultDataDir()
        {
            string localLow = null;
            IntPtr pPath = IntPtr.Zero;
            try
            {
                Guid id = FolderIdLocalAppDataLow;
                int hr = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out pPath);
                if (hr == 0 && pPath != IntPtr.Zero)
                {
                    localLow = Marshal.PtrToStringUni(pPath);
                }
            }
            catch
            {
                localLow = null;
            }
            finally
            {
                if (pPath != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(pPath);
                }
            }

            if (string.IsNullOrEmpty(localLow))
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                localLow = Path.Combine(profile, "AppData\\LocalLow");
            }

            return Path.Combine(localLow, "iFly Info Tek\\iFlyIME");
        }

        public static PositionConfig Read(string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir))
            {
                dataDir = GetDefaultDataDir();
            }

            string kvPath = Path.Combine(dataDir, "config.kv");
            string crcPath = Path.Combine(dataDir, "config.crc");
            string kvBakPath = Path.Combine(dataDir, "config.kv.bak_pos");
            string crcBakPath = Path.Combine(dataDir, "config.crc.bak_pos");

            PositionConfig cfg = new PositionConfig();
            cfg.DataDir = dataDir;
            cfg.BackupExists = File.Exists(kvBakPath) && File.Exists(crcBakPath);

            if (!File.Exists(kvPath))
            {
                cfg.FilesExist = false;
                return cfg;
            }

            if (!File.Exists(crcPath))
            {
                throw new InvalidDataException("Missing config.crc alongside config.kv: " + crcPath);
            }

            byte[] kvBytes = ReadAllBytesShared(kvPath);
            byte[] crcBytes = ReadAllBytesShared(crcPath);
            uint crc;
            List<KvEntry> entries = ParseAndVerify(kvBytes, crcBytes, out crc);

            cfg.FilesExist = true;
            cfg.Crc32 = crc;
            cfg.RecordCount = entries.Count;
            cfg.Entries = entries;

            for (int i = 0; i < entries.Count; i++)
            {
                KvEntry entry = entries[i];
                if (entry.Key == KeyLeft)
                {
                    int val;
                    if (int.TryParse(entry.Value, out val))
                    {
                        cfg.HasLeft = true;
                        cfg.Left = val;
                    }
                }
                else if (entry.Key == KeyTop)
                {
                    int val;
                    if (int.TryParse(entry.Value, out val))
                    {
                        cfg.HasTop = true;
                        cfg.Top = val;
                    }
                }
            }

            return cfg;
        }

        public static void EnsureBackup(string dataDir)
        {
            string kvPath = Path.Combine(dataDir, "config.kv");
            string crcPath = Path.Combine(dataDir, "config.crc");
            string kvBakPath = Path.Combine(dataDir, "config.kv.bak_pos");
            string crcBakPath = Path.Combine(dataDir, "config.crc.bak_pos");

            if (File.Exists(kvPath) && !File.Exists(kvBakPath))
            {
                File.WriteAllBytes(kvBakPath, ReadAllBytesShared(kvPath));
            }
            if (File.Exists(crcPath) && !File.Exists(crcBakPath))
            {
                File.WriteAllBytes(crcBakPath, ReadAllBytesShared(crcPath));
            }
        }

        public static PositionConfig SetPosition(string dataDir, int left, int top)
        {
            if (string.IsNullOrEmpty(dataDir))
            {
                dataDir = GetDefaultDataDir();
            }

            string kvPath = Path.Combine(dataDir, "config.kv");
            string crcPath = Path.Combine(dataDir, "config.crc");

            if (!File.Exists(kvPath) || !File.Exists(crcPath))
            {
                throw new FileNotFoundException("iFlyIME config.kv or config.crc not found in: " + dataDir);
            }

            EnsureBackup(dataDir);

            byte[] kvBytes = ReadAllBytesShared(kvPath);
            byte[] crcBytes = ReadAllBytesShared(crcPath);
            uint oldCrc;
            List<KvEntry> entries = ParseAndVerify(kvBytes, crcBytes, out oldCrc);

            List<KvEntry> updated = new List<KvEntry>();
            bool setLeft = false;
            bool setTop = false;
            string leftStr = left.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string topStr = top.ToString(System.Globalization.CultureInfo.InvariantCulture);

            for (int i = 0; i < entries.Count; i++)
            {
                KvEntry e = entries[i];
                if (e.Key == LegacyKeyLeft || e.Key == LegacyKeyTop)
                {
                    continue;
                }
                if (e.Key == KeyLeft)
                {
                    if (!setLeft)
                    {
                        updated.Add(new KvEntry { Key = KeyLeft, Value = leftStr });
                        setLeft = true;
                    }
                    continue;
                }
                if (e.Key == KeyTop)
                {
                    if (!setTop)
                    {
                        updated.Add(new KvEntry { Key = KeyTop, Value = topStr });
                        setTop = true;
                    }
                    continue;
                }
                updated.Add(e);
            }

            if (!setLeft)
            {
                updated.Add(new KvEntry { Key = KeyLeft, Value = leftStr });
            }
            if (!setTop)
            {
                updated.Add(new KvEntry { Key = KeyTop, Value = topStr });
            }

            WriteEntries(kvPath, crcPath, updated);
            return Read(dataDir);
        }

        public static PositionConfig ResetToDefault(string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir))
            {
                dataDir = GetDefaultDataDir();
            }

            string kvPath = Path.Combine(dataDir, "config.kv");
            string crcPath = Path.Combine(dataDir, "config.crc");

            if (!File.Exists(kvPath) || !File.Exists(crcPath))
            {
                throw new FileNotFoundException("iFlyIME config.kv or config.crc not found in: " + dataDir);
            }

            EnsureBackup(dataDir);

            byte[] kvBytes = ReadAllBytesShared(kvPath);
            byte[] crcBytes = ReadAllBytesShared(crcPath);
            uint oldCrc;
            List<KvEntry> entries = ParseAndVerify(kvBytes, crcBytes, out oldCrc);

            List<KvEntry> filtered = new List<KvEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                KvEntry e = entries[i];
                if (e.Key == KeyLeft || e.Key == KeyTop || e.Key == LegacyKeyLeft || e.Key == LegacyKeyTop)
                {
                    continue;
                }
                filtered.Add(e);
            }

            WriteEntries(kvPath, crcPath, filtered);
            return Read(dataDir);
        }

        public static PositionConfig RestoreBackup(string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir))
            {
                dataDir = GetDefaultDataDir();
            }

            string kvPath = Path.Combine(dataDir, "config.kv");
            string crcPath = Path.Combine(dataDir, "config.crc");
            string kvBakPath = Path.Combine(dataDir, "config.kv.bak_pos");
            string crcBakPath = Path.Combine(dataDir, "config.crc.bak_pos");

            if (!File.Exists(kvBakPath) || !File.Exists(crcBakPath))
            {
                throw new FileNotFoundException("Backup files (config.kv.bak_pos / config.crc.bak_pos) do not exist.");
            }

            byte[] kvBak = ReadAllBytesShared(kvBakPath);
            byte[] crcBak = ReadAllBytesShared(crcBakPath);
            uint crc;
            ParseAndVerify(kvBak, crcBak, out crc);

            WriteAllBytesInPlace(kvPath, kvBak);
            WriteAllBytesInPlace(crcPath, crcBak);
            return Read(dataDir);
        }

        public static List<KvEntry> ParseAndVerify(byte[] kvBytes, byte[] crcBytes, out uint crc32)
        {
            if (kvBytes == null || kvBytes.Length < 8)
            {
                throw new InvalidDataException("config.kv is too short or missing.");
            }
            if (crcBytes == null || crcBytes.Length != 4)
            {
                throw new InvalidDataException("config.crc must be exactly 4 bytes.");
            }

            ulong payloadLen64 = BitConverter.ToUInt64(kvBytes, 0);
            if (payloadLen64 > (ulong)(kvBytes.Length - 8))
            {
                throw new InvalidDataException("config.kv payload length exceeds file size.");
            }
            int payloadLen = (int)payloadLen64;

            for (int i = 8 + payloadLen; i < kvBytes.Length; i++)
            {
                if (kvBytes[i] != 0)
                {
                    throw new InvalidDataException("config.kv contains unexpected non-zero trailing data.");
                }
            }

            uint expectedCrc = BitConverter.ToUInt32(crcBytes, 0);
            uint actualCrc = Crc32.Compute(kvBytes, 8, payloadLen);
            if (actualCrc != expectedCrc)
            {
                throw new InvalidDataException(string.Format(
                    "config.crc mismatch: expected 0x{0:X8}, computed 0x{1:X8}.",
                    expectedCrc, actualCrc));
            }

            byte[] payload = new byte[payloadLen];
            Buffer.BlockCopy(kvBytes, 8, payload, 0, payloadLen);

            List<KvEntry> entries = ParsePayload(payload);
            byte[] reencoded = EncodePayload(entries);
            if (!BytesEqual(payload, reencoded))
            {
                throw new InvalidDataException("config.kv round-trip verification failed due to unexpected record structure.");
            }

            crc32 = actualCrc;
            return entries;
        }

        public static List<KvEntry> ParsePayload(byte[] payload)
        {
            List<KvEntry> result = new List<KvEntry>();
            int pos = 0;
            while (pos < payload.Length)
            {
                if (payload[pos] != 0x0B)
                {
                    throw new InvalidDataException(string.Format("Unexpected record tag 0x{0:X2} at offset {1}.", payload[pos], pos));
                }
                pos++;

                int bodyLen = ReadVarint(payload, ref pos);
                if (bodyLen < 0 || pos + bodyLen > payload.Length)
                {
                    throw new InvalidDataException("Truncated record body in config.kv.");
                }

                int bp = pos;
                int bodyEnd = pos + bodyLen;
                pos = bodyEnd;

                if (bp >= bodyEnd || payload[bp] != 0x0A)
                {
                    throw new InvalidDataException("Unexpected key tag in config.kv record.");
                }
                bp++;

                int keyLen = ReadVarint(payload, ref bp);
                if (keyLen < 0 || bp + keyLen > bodyEnd)
                {
                    throw new InvalidDataException("Invalid key length in config.kv record.");
                }
                string key = Encoding.UTF8.GetString(payload, bp, keyLen);
                bp += keyLen;

                if (bp >= bodyEnd || payload[bp] != 0x12)
                {
                    throw new InvalidDataException("Unexpected value tag in config.kv record.");
                }
                bp++;

                int valLen = ReadVarint(payload, ref bp);
                if (valLen < 0 || bp + valLen > bodyEnd)
                {
                    throw new InvalidDataException("Invalid value length in config.kv record.");
                }
                string val = Encoding.UTF8.GetString(payload, bp, valLen);
                bp += valLen;

                if (bodyEnd - bp != RecordTrailer.Length)
                {
                    throw new InvalidDataException("Unexpected record trailer length in config.kv.");
                }
                for (int t = 0; t < RecordTrailer.Length; t++)
                {
                    if (payload[bp + t] != RecordTrailer[t])
                    {
                        throw new InvalidDataException("Unexpected record trailer magic in config.kv.");
                    }
                }

                result.Add(new KvEntry { Key = key, Value = val });
            }
            return result;
        }

        public static byte[] EncodePayload(List<KvEntry> entries)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    byte[] keyBytes = Encoding.UTF8.GetBytes(entries[i].Key ?? string.Empty);
                    byte[] valBytes = Encoding.UTF8.GetBytes(entries[i].Value ?? string.Empty);

                    using (MemoryStream body = new MemoryStream())
                    {
                        body.WriteByte(0x0A);
                        WriteVarint(body, keyBytes.Length);
                        body.Write(keyBytes, 0, keyBytes.Length);
                        body.WriteByte(0x12);
                        WriteVarint(body, valBytes.Length);
                        body.Write(valBytes, 0, valBytes.Length);
                        body.Write(RecordTrailer, 0, RecordTrailer.Length);

                        byte[] bodyBytes = body.ToArray();
                        ms.WriteByte(0x0B);
                        WriteVarint(ms, bodyBytes.Length);
                        ms.Write(bodyBytes, 0, bodyBytes.Length);
                    }
                }
                return ms.ToArray();
            }
        }

        public static int ReadVarint(byte[] buf, ref int pos)
        {
            uint result = 0;
            int shift = 0;
            while (pos < buf.Length)
            {
                byte b = buf[pos++];
                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    return (int)result;
                }
                shift += 7;
                if (shift >= 35)
                {
                    throw new InvalidDataException("Malformed varint in config.kv.");
                }
            }
            throw new InvalidDataException("Unexpected EOF while reading varint.");
        }

        public static void WriteVarint(Stream stream, int value)
        {
            uint v = (uint)value;
            while (true)
            {
                byte b = (byte)(v & 0x7Fu);
                v >>= 7;
                if (v != 0)
                {
                    stream.WriteByte((byte)(b | 0x80u));
                }
                else
                {
                    stream.WriteByte(b);
                    return;
                }
            }
        }

        private static void WriteEntries(string kvPath, string crcPath, List<KvEntry> entries)
        {
            byte[] payload = EncodePayload(entries);
            int rawLen = 8 + payload.Length;
            int totalSize = ((rawLen + 4095) / 4096) * 4096;
            if (totalSize < 4096)
            {
                totalSize = 4096;
            }

            byte[] kvOut = new byte[totalSize];
            byte[] lenBytes = BitConverter.GetBytes((ulong)payload.Length);
            Buffer.BlockCopy(lenBytes, 0, kvOut, 0, 8);
            Buffer.BlockCopy(payload, 0, kvOut, 8, payload.Length);

            uint crc = Crc32.Compute(payload, 0, payload.Length);
            byte[] crcOut = BitConverter.GetBytes(crc);

            WriteAllBytesInPlace(kvPath, kvOut);
            WriteAllBytesInPlace(crcPath, crcOut);
        }

        private static byte[] ReadAllBytesShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] buf = new byte[(int)fs.Length];
                int read = 0;
                while (read < buf.Length)
                {
                    int n = fs.Read(buf, read, buf.Length - read);
                    if (n <= 0)
                    {
                        break;
                    }
                    read += n;
                }
                return buf;
            }
        }

        private static void WriteAllBytesInPlace(string path, byte[] data)
        {
            FileMode mode = File.Exists(path) ? FileMode.Open : FileMode.Create;
            using (FileStream fs = new FileStream(path, mode, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                fs.Seek(0, SeekOrigin.Begin);
                fs.Write(data, 0, data.Length);
                fs.SetLength(data.Length);
                fs.Flush();
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
