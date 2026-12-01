using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Threading;

namespace IFlyImePositioner
{
    /// <summary>
    /// Synchronizes position settings into iFlyIME's live shared memory mapping
    /// (Local\__G_FILE_MAPPING_IFLY_IME_CONFIG__).
    /// </summary>
    public static class SharedMemoryConfig
    {
        private const string ShmName = "Local\\__G_FILE_MAPPING_IFLY_IME_CONFIG__";
        private const string MutexName = "G_METUX_IFLY_IME_METUX_CONFIG__";
        private const int SlotStride = 516;
        private const int MaxSlots = 991;

        private sealed class Slot
        {
            public int Hdr;
            public string Key;
            public string Val;
        }

        public static bool TrySyncPosition(int? left, int? top, out string statusMessage)
        {
            try
            {
                using (MemoryMappedFile mmf = MemoryMappedFile.OpenExisting(ShmName, MemoryMappedFileRights.ReadWrite))
                using (MemoryMappedViewAccessor acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.ReadWrite))
                {
                    if (acc.Capacity < MaxSlots * SlotStride)
                    {
                        statusMessage = "Shared memory capacity mismatch; skipped live sync.";
                        return false;
                    }

                    Mutex mtx = null;
                    bool hasMutex = Mutex.TryOpenExisting(MutexName, out mtx);
                    bool locked = false;
                    try
                    {
                        if (hasMutex)
                        {
                            try
                            {
                                locked = mtx.WaitOne(3000);
                            }
                            catch (AbandonedMutexException)
                            {
                                locked = true;
                            }
                            if (!locked)
                            {
                                statusMessage = "Timed out waiting for iFlyIME config mutex.";
                                return false;
                            }
                        }

                        List<Slot> existing = ReadOccupiedSlots(acc);
                        int oldCount = existing.Count;

                        List<Slot> rebuilt = new List<Slot>();
                        for (int i = 0; i < existing.Count; i++)
                        {
                            Slot s = existing[i];
                            if (s.Key == KvConfigStore.LegacyKeyLeft || s.Key == KvConfigStore.LegacyKeyTop ||
                                s.Key == KvConfigStore.KeyLeft || s.Key == KvConfigStore.KeyTop)
                            {
                                continue;
                            }
                            rebuilt.Add(s);
                        }

                        if (left.HasValue)
                        {
                            rebuilt.Add(new Slot
                            {
                                Hdr = 0,
                                Key = KvConfigStore.KeyLeft,
                                Val = left.Value.ToString(CultureInfo.InvariantCulture)
                            });
                        }
                        if (top.HasValue)
                        {
                            rebuilt.Add(new Slot
                            {
                                Hdr = 0,
                                Key = KvConfigStore.KeyTop,
                                Val = top.Value.ToString(CultureInfo.InvariantCulture)
                            });
                        }

                        WriteSlots(acc, rebuilt, oldCount);
                        statusMessage = left.HasValue && top.HasValue
                            ? string.Format("Synced to live shared memory ({0} slots).", rebuilt.Count)
                            : string.Format("Cleared position keys from live shared memory ({0} slots).", rebuilt.Count);
                        return true;
                    }
                    finally
                    {
                        if (locked && mtx != null)
                        {
                            mtx.ReleaseMutex();
                        }
                        if (mtx != null)
                        {
                            mtx.Dispose();
                        }
                    }
                }
            }
            catch (FileNotFoundException)
            {
                statusMessage = "Live shared memory is not open (iFlyIME not active yet); disk config will apply on next start.";
                return false;
            }
            catch (Exception ex)
            {
                statusMessage = "Live shared memory sync warning: " + ex.Message;
                return false;
            }
        }

        public static bool TrySyncFromEntries(List<KvEntry> entries, out string statusMessage)
        {
            int? left = null;
            int? top = null;
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Key == KvConfigStore.KeyLeft)
                    {
                        int v;
                        if (int.TryParse(entries[i].Value, out v))
                        {
                            left = v;
                        }
                    }
                    else if (entries[i].Key == KvConfigStore.KeyTop)
                    {
                        int v;
                        if (int.TryParse(entries[i].Value, out v))
                        {
                            top = v;
                        }
                    }
                }
            }
            return TrySyncPosition(left, top, out statusMessage);
        }

        private static List<Slot> ReadOccupiedSlots(MemoryMappedViewAccessor acc)
        {
            List<Slot> list = new List<Slot>();
            byte[] kb = new byte[256];
            byte[] vb = new byte[256];

            for (int s = 0; s < MaxSlots; s++)
            {
                int off = s * SlotStride;
                int hdr = acc.ReadInt32(off);
                acc.ReadArray(off + 4, kb, 0, 256);
                int kl = Array.IndexOf(kb, (byte)0);
                if (kl < 0)
                {
                    kl = 256;
                }
                if (kl == 0)
                {
                    break;
                }

                acc.ReadArray(off + 260, vb, 0, 256);
                int vl = Array.IndexOf(vb, (byte)0);
                if (vl < 0)
                {
                    vl = 256;
                }

                list.Add(new Slot
                {
                    Hdr = hdr,
                    Key = Encoding.UTF8.GetString(kb, 0, kl),
                    Val = Encoding.UTF8.GetString(vb, 0, vl)
                });
            }
            return list;
        }

        private static void WriteSlots(MemoryMappedViewAccessor acc, List<Slot> slots, int oldCount)
        {
            if (slots.Count >= MaxSlots)
            {
                throw new InvalidOperationException("Shared memory slot limit reached.");
            }

            for (int s = 0; s < slots.Count; s++)
            {
                int off = s * SlotStride;
                byte[] kbuf = new byte[256];
                byte[] vbuf = new byte[256];
                byte[] kbytes = Encoding.UTF8.GetBytes(slots[s].Key ?? string.Empty);
                byte[] vbytes = Encoding.UTF8.GetBytes(slots[s].Val ?? string.Empty);
                if (kbytes.Length >= 256 || vbytes.Length >= 256)
                {
                    throw new ArgumentException("Shared memory entry exceeds 255 UTF-8 bytes.");
                }
                Buffer.BlockCopy(kbytes, 0, kbuf, 0, kbytes.Length);
                Buffer.BlockCopy(vbytes, 0, vbuf, 0, vbytes.Length);

                acc.Write(off, slots[s].Hdr);
                acc.WriteArray(off + 4, kbuf, 0, 256);
                acc.WriteArray(off + 260, vbuf, 0, 256);
            }

            byte[] zeroSlot = new byte[SlotStride];
            int clearEnd = Math.Min(MaxSlots, Math.Max(oldCount, slots.Count + 1));
            for (int s = slots.Count; s < clearEnd; s++)
            {
                acc.WriteArray(s * SlotStride, zeroSlot, 0, SlotStride);
            }
            acc.Flush();
        }
    }
}
