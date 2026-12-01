using System;

namespace IFlyImePositioner
{
    /// <summary>
    /// Standard IEEE 802.3 CRC32 (matches zlib.crc32 used by iFlyIME config.crc).
    /// </summary>
    public static class Crc32
    {
        private static readonly uint[] Table = CreateTable();

        private static uint[] CreateTable()
        {
            uint[] table = new uint[256];
            const uint poly = 0xEDB88320u;
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                {
                    if ((c & 1u) != 0)
                    {
                        c = poly ^ (c >> 1);
                    }
                    else
                    {
                        c >>= 1;
                    }
                }
                table[i] = c;
            }
            return table;
        }

        public static uint Compute(byte[] data, int offset, int count)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }
            if (offset < 0 || count < 0 || offset + count > data.Length)
            {
                throw new ArgumentOutOfRangeException("count");
            }

            uint crc = 0xFFFFFFFFu;
            int end = offset + count;
            for (int i = offset; i < end; i++)
            {
                byte index = (byte)((crc ^ data[i]) & 0xFFu);
                crc = (crc >> 8) ^ Table[index];
            }
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
