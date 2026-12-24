using System;
using System.IO;

namespace WinToTV
{
    /// <summary>
    /// Windows can only write H.264 + AAC as an MPEG program stream, but TVs expect a transport stream
    /// for live video. This repackages the same encoded data without encoding it again.
    /// </summary>
    sealed class TransportMuxer
    {
        const int PmtPid = 0x1000, VideoPid = 0x100, AudioPid = 0x101;
        const long Offset = 90000, PcrLead = 45000;
        readonly bool audio;
        readonly MemoryStream video = new MemoryStream();
        readonly byte[] packet = new byte[188];
        readonly byte[] pat, pmt;
        int patCount, pmtCount, videoCount, audioCount, pendingLength;
        byte[] pending = new byte[1 << 20];
        long videoPts, videoDts;
        bool started;

        /// <summary>Called with whole packets. The flag marks data that begins with a keyframe.</summary>
        public Action<byte[], bool> Output;

        public TransportMuxer(bool audio)
        {
            this.audio = audio;
            pat = Table(0, new byte[] { 0x00, 0xB0, 13, 0, 1, 0xC1, 0, 0, 0, 1, 0xE0 | (PmtPid >> 8), PmtPid & 0xFF });
            byte[] v = { 0x1B, 0xE0 | (VideoPid >> 8), VideoPid & 0xFF, 0xF0, 0 };
            byte[] a = { 0x0F, 0xE0 | (AudioPid >> 8), AudioPid & 0xFF, 0xF0, 0 };
            MemoryStream m = new MemoryStream();
            byte[] head = { 0x02, 0xB0, (byte)(audio ? 23 : 18), 0, 1, 0xC1, 0, 0, 0xE0 | (VideoPid >> 8), VideoPid & 0xFF, 0xF0, 0 };
            m.Write(head, 0, head.Length);
            m.Write(v, 0, 5);
            if (audio) m.Write(a, 0, 5);
            pmt = Table(PmtPid, m.ToArray());
        }

        static byte[] Table(int pid, byte[] section)
        {
            byte[] p = new byte[188];
            for (int i = 0; i < p.Length; i++) p[i] = 0xFF;
            p[0] = 0x47; p[1] = (byte)(0x40 | (pid >> 8)); p[2] = (byte)pid; p[3] = 0x10; p[4] = 0;
            Buffer.BlockCopy(section, 0, p, 5, section.Length);
            uint crc = 0xFFFFFFFF;
            foreach (byte b in section)
            {
                crc ^= (uint)b << 24;
                for (int i = 0; i < 8; i++) crc = (crc & 0x80000000) != 0 ? (crc << 1) ^ 0x04C11DB7 : crc << 1;
            }
            for (int i = 0; i < 4; i++) p[5 + section.Length + i] = (byte)(crc >> (24 - 8 * i));
            return p;
        }

        public void Feed(byte[] data, int count)
        {
            if (pendingLength + count > pending.Length) Array.Resize(ref pending, Math.Max(pending.Length * 2, pendingLength + count));
            Buffer.BlockCopy(data, 0, pending, pendingLength, count);
            pendingLength += count;
            int i = 0;
            while (i + 14 <= pendingLength)
            {
                if (pending[i] != 0 || pending[i + 1] != 0 || pending[i + 2] != 1) { i++; continue; }
                int id = pending[i + 3];
                if (id == 0xB9) { i += 4; continue; }
                int size = id == 0xBA ? 14 + (pending[i + 13] & 7) : 6 + ((pending[i + 4] << 8) | pending[i + 5]);
                if (i + size > pendingLength) break;
                if (id == 0xE0) Video(i, size);
                else if (id == 0xC0 && audio) Audio(i, size);
                i += size;
            }
            pendingLength -= i;
            Buffer.BlockCopy(pending, i, pending, 0, pendingLength);
        }

        static long ReadTime(byte[] b, int p)
        {
            return ((long)(b[p] & 14) << 29) | ((long)b[p + 1] << 22) | ((long)(b[p + 2] & 254) << 14) | ((long)b[p + 3] << 7) | ((long)b[p + 4] >> 1);
        }

        static void WriteTime(byte[] b, int p, int mark, long t)
        {
            b[p] = (byte)((mark << 4) | (int)((t >> 29) & 14) | 1);
            b[p + 1] = (byte)(t >> 22);
            b[p + 2] = (byte)(((t >> 14) & 254) | 1);
            b[p + 3] = (byte)(t >> 7);
            b[p + 4] = (byte)(((t << 1) & 254) | 1);
        }

        // A large picture arrives in several pieces; only the first one has a timestamp.
        void Video(int start, int size)
        {
            int flags = pending[start + 7] >> 6, body = start + 9 + pending[start + 8];
            if ((flags & 2) != 0)
            {
                FlushVideo();
                videoPts = ReadTime(pending, start + 9);
                videoDts = flags == 3 ? ReadTime(pending, start + 14) : videoPts;
            }
            video.Write(pending, body, start + size - body);
        }

        void FlushVideo()
        {
            if (video.Length == 0) return;
            byte[] es = video.GetBuffer();
            int length = (int)video.Length;
            bool key = HasKeyframe(es, length);
            started |= key;
            if (started)
            {
                byte[] pes = new byte[19 + length];
                pes[2] = 1; pes[3] = 0xE0; pes[6] = 0x84; pes[7] = 0xC0; pes[8] = 10;
                WriteTime(pes, 9, 3, videoPts + Offset);
                WriteTime(pes, 14, 1, videoDts + Offset);
                Buffer.BlockCopy(es, 0, pes, 19, length);
                MemoryStream o = new MemoryStream(length + length / 40 + 1024);
                if (key)
                {
                    pat[3] = (byte)(0x10 | (patCount++ & 15)); o.Write(pat, 0, 188);
                    pmt[3] = (byte)(0x10 | (pmtCount++ & 15)); o.Write(pmt, 0, 188);
                }
                Packetise(o, VideoPid, ref videoCount, pes, videoDts + Offset - PcrLead, key);
                Output(o.ToArray(), key);
            }
            video.SetLength(0);
        }

        static bool HasKeyframe(byte[] b, int length)
        {
            for (int i = 0; i + 3 < length; i++)
            {
                if (b[i] != 0 || b[i + 1] != 0 || b[i + 2] != 1) continue;
                int type = b[i + 3] & 31;
                if (type == 5) return true;
                if (type == 1) return false;
            }
            return false;
        }

        void Audio(int start, int size)
        {
            if (!started) return;
            byte[] pes = new byte[size];
            Buffer.BlockCopy(pending, start, pes, 0, size);
            int flags = pes[7] >> 6;
            if ((flags & 2) != 0) WriteTime(pes, 9, flags, ReadTime(pes, 9) + Offset);
            if (flags == 3) WriteTime(pes, 14, 1, ReadTime(pes, 14) + Offset);
            pes[6] |= 4;
            MemoryStream o = new MemoryStream(size + 1024);
            Packetise(o, AudioPid, ref audioCount, pes, -1, false);
            Output(o.ToArray(), false);
        }

        void Packetise(Stream o, int pid, ref int counter, byte[] pes, long pcr, bool key)
        {
            int p = 0;
            while (p < pes.Length)
            {
                bool first = p == 0;
                // Adaptation field size, including its own length byte.
                int field = first && pcr >= 0 ? 8 : 0;
                int take = Math.Min(184 - field, pes.Length - p);
                int used = field;
                field = 184 - take;
                packet[0] = 0x47;
                packet[1] = (byte)((first ? 0x40 : 0) | (pid >> 8));
                packet[2] = (byte)pid;
                packet[3] = (byte)((field > 0 ? 0x30 : 0x10) | (counter++ & 15));
                if (field > 0)
                {
                    packet[4] = (byte)(field - 1);
                    if (field > 1) packet[5] = 0;
                    for (int i = 6; i < 4 + field; i++) packet[i] = 0xFF;
                    if (used > 0)
                    {
                        packet[5] = (byte)(0x10 | (key ? 0x40 : 0));
                        packet[6] = (byte)(pcr >> 25); packet[7] = (byte)(pcr >> 17); packet[8] = (byte)(pcr >> 9); packet[9] = (byte)(pcr >> 1);
                        packet[10] = (byte)(((pcr & 1) << 7) | 0x7E); packet[11] = 0;
                    }
                }
                Buffer.BlockCopy(pes, p, packet, 4 + field, take);
                o.Write(packet, 0, 188);
                p += take;
            }
        }
    }
}
