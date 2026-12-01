using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IFlyImePositioner;

internal static class SelfTest
{
    private static int Main()
    {
        try
        {
            TestCrc32KnownVector();
            TestVarintRoundTrip();
            TestKvStoreLifecycle();
            TestCrcMismatchRejection();
            Console.WriteLine("[PASS] All tests passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[FAIL] " + ex.ToString());
            return 1;
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception("Assertion failed: " + message);
        }
    }

    private static void TestCrc32KnownVector()
    {
        byte[] sample = Encoding.ASCII.GetBytes("123456789");
        uint crc = Crc32.Compute(sample, 0, sample.Length);
        Assert(crc == 0xCBF43926u, string.Format("Expected 0xCBF43926, got 0x{0:X8}", crc));
    }

    private static void TestVarintRoundTrip()
    {
        int[] values = new int[] { 0, 1, 127, 128, 300, 16384, 1048576 };
        for (int i = 0; i < values.Length; i++)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                KvConfigStore.WriteVarint(ms, values[i]);
                byte[] buf = ms.ToArray();
                int pos = 0;
                int decoded = KvConfigStore.ReadVarint(buf, ref pos);
                Assert(decoded == values[i], string.Format("Varint mismatch for {0}: got {1}", values[i], decoded));
                Assert(pos == buf.Length, "Varint consumed unexpected byte count");
            }
        }
    }

    private static void TestKvStoreLifecycle()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "iflyime-pos-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            List<KvEntry> seed = new List<KvEntry>();
            seed.Add(new KvEntry { Key = "sample_version", Value = "3.0.1750" });
            seed.Add(new KvEntry { Key = "sample_flag", Value = "1" });
            seed.Add(new KvEntry { Key = KvConfigStore.LegacyKeyLeft, Value = "999" });
            seed.Add(new KvEntry { Key = KvConfigStore.LegacyKeyTop, Value = "888" });
            seed.Add(new KvEntry { Key = "empty_key", Value = "" });

            byte[] payload = KvConfigStore.EncodePayload(seed);
            byte[] kvRaw = new byte[4096];
            Buffer.BlockCopy(BitConverter.GetBytes((ulong)payload.Length), 0, kvRaw, 0, 8);
            Buffer.BlockCopy(payload, 0, kvRaw, 8, payload.Length);
            byte[] crcRaw = BitConverter.GetBytes(Crc32.Compute(payload, 0, payload.Length));

            string kvPath = Path.Combine(tempDir, "config.kv");
            string crcPath = Path.Combine(tempDir, "config.crc");
            File.WriteAllBytes(kvPath, kvRaw);
            File.WriteAllBytes(crcPath, crcRaw);

            // 1. SetPosition should create .bak_pos, remove legacy space keys, and write underscore keys
            PositionConfig cfg1 = KvConfigStore.SetPosition(tempDir, 1610, 956);
            Assert(cfg1.FilesExist, "FilesExist should be true");
            Assert(cfg1.BackupExists, "BackupExists should be true");
            Assert(cfg1.HasLeft && cfg1.Left == 1610, "Left should be 1610");
            Assert(cfg1.HasTop && cfg1.Top == 956, "Top should be 956");
            Assert(File.ReadAllBytes(kvPath).Length % 4096 == 0, "config.kv must remain 4096-byte aligned");
            for (int i = 0; i < cfg1.Entries.Count; i++)
            {
                Assert(cfg1.Entries[i].Key != KvConfigStore.LegacyKeyLeft, "LegacyKeyLeft must be removed");
                Assert(cfg1.Entries[i].Key != KvConfigStore.LegacyKeyTop, "LegacyKeyTop must be removed");
            }

            // 2. Second SetPosition must NOT overwrite existing .bak_pos
            PositionConfig cfg2 = KvConfigStore.SetPosition(tempDir, 120, 240);
            Assert(cfg2.Left == 120 && cfg2.Top == 240, "Left/Top should update to 120/240");
            byte[] bakKvAfter2nd = File.ReadAllBytes(Path.Combine(tempDir, "config.kv.bak_pos"));
            Assert(BytesEqual(bakKvAfter2nd, kvRaw), "Original backup must not be overwritten");

            // 3. ResetToDefault removes Windows_Left and Windows_Top but keeps other keys
            PositionConfig cfgReset = KvConfigStore.ResetToDefault(tempDir);
            Assert(!cfgReset.HasLeft && !cfgReset.HasTop, "Reset should clear Left/Top");
            Assert(cfgReset.RecordCount == 3, "Expected 3 remaining records after reset");

            // 4. RestoreBackup brings back original exact bytes
            PositionConfig cfgRestored = KvConfigStore.RestoreBackup(tempDir);
            Assert(BytesEqual(File.ReadAllBytes(kvPath), kvRaw), "Restored config.kv must match original bytes");
            Assert(BytesEqual(File.ReadAllBytes(crcPath), crcRaw), "Restored config.crc must match original bytes");
            Assert(cfgRestored.RecordCount == 5, "Restored record count mismatch");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    private static void TestCrcMismatchRejection()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "iflyime-crc-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            List<KvEntry> seed = new List<KvEntry>();
            seed.Add(new KvEntry { Key = "sample_key", Value = "sample_val" });
            byte[] payload = KvConfigStore.EncodePayload(seed);
            byte[] kvRaw = new byte[4096];
            Buffer.BlockCopy(BitConverter.GetBytes((ulong)payload.Length), 0, kvRaw, 0, 8);
            Buffer.BlockCopy(payload, 0, kvRaw, 8, payload.Length);
            byte[] crcRaw = BitConverter.GetBytes(Crc32.Compute(payload, 0, payload.Length) ^ 0x1u);

            File.WriteAllBytes(Path.Combine(tempDir, "config.kv"), kvRaw);
            File.WriteAllBytes(Path.Combine(tempDir, "config.crc"), crcRaw);

            bool threw = false;
            try
            {
                KvConfigStore.Read(tempDir);
            }
            catch (InvalidDataException)
            {
                threw = true;
            }
            Assert(threw, "Expected InvalidDataException on CRC mismatch");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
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
