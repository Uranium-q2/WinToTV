using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace WinToTV
{
    /// <summary>
    /// Receives the encoder's output and serves it as a transport stream over HTTP to one TV.
    /// Every new viewer starts at the latest keyframe, so the picture appears at once.
    /// </summary>
    sealed class Broadcaster : IStream, IDisposable
    {
        const int MaxQueued = 24 * 1024 * 1024;
        public const string Features = "DLNA.ORG_OP=00;DLNA.ORG_CI=1;DLNA.ORG_FLAGS=01700000000000000000000000000000";

        sealed class Viewer { public readonly Queue<byte[]> Queue = new Queue<byte[]>(); public int Bytes; public bool Dropped; }

        readonly object gate = new object();
        readonly List<Viewer> viewers = new List<Viewer>();
        readonly MemoryStream sinceKeyframe = new MemoryStream();
        readonly TransportMuxer muxer;
        readonly TcpListener listener;
        readonly IPAddress allowed;
        readonly string path;
        volatile bool closed;
        long position;

        public readonly string Url;
        public long BytesSent;
        public int ViewerCount { get { lock (gate) return viewers.Count; } }

        public Broadcaster(IPAddress local, IPAddress tv, bool audio)
        {
            muxer = new TransportMuxer(audio);
            muxer.Output = Publish;
            allowed = tv;
            path = "/" + Guid.NewGuid().ToString("N") + ".ts";
            listener = new TcpListener(local, 0);
            listener.Start();
            Url = "http://" + local + ":" + ((IPEndPoint)listener.LocalEndpoint).Port + path;
            Thread t = new Thread(Accept);
            t.IsBackground = true;
            t.Start();
        }

        void Accept()
        {
            while (!closed)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); }
                catch (SocketException) { return; }
                catch (ObjectDisposedException) { return; }
                catch (InvalidOperationException) { return; }
                // Only the chosen TV may watch this screen.
                if (!((IPEndPoint)c.Client.RemoteEndPoint).Address.Equals(allowed)) { c.Close(); continue; }
                Thread t = new Thread(delegate () { Serve(c); });
                t.IsBackground = true;
                t.Start();
            }
        }

        void Serve(TcpClient c)
        {
            Viewer v = null;
            try
            {
                c.NoDelay = true;
                c.ReceiveTimeout = 10000;
                c.SendTimeout = 10000;
                NetworkStream s = c.GetStream();
                string request = ReadHeader(s);
                string[] first = request.Split('\r')[0].Split(' ');
                bool found = first.Length > 1 && first[1] == path && (first[0] == "GET" || first[0] == "HEAD");
                string head = found
                    ? "HTTP/1.1 200 OK\r\nContent-Type: video/mpeg\r\nAccept-Ranges: none\r\nCache-Control: no-cache\r\n" +
                      "transferMode.dlna.org: Streaming\r\ncontentFeatures.dlna.org: " + Features + "\r\nConnection: close\r\n\r\n"
                    : "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                byte[] h = Encoding.ASCII.GetBytes(head);
                s.Write(h, 0, h.Length);
                if (!found || first[0] == "HEAD") return;

                v = new Viewer();
                lock (gate)
                {
                    if (sinceKeyframe.Length > 0) Push(v, sinceKeyframe.ToArray());
                    viewers.Add(v);
                }
                while (!closed)
                {
                    byte[] block;
                    lock (gate)
                    {
                        while (v.Queue.Count == 0 && !closed && !v.Dropped) Monitor.Wait(gate, 500);
                        if (closed || v.Dropped) return;
                        block = v.Queue.Dequeue();
                        v.Bytes -= block.Length;
                    }
                    s.Write(block, 0, block.Length);
                    Interlocked.Add(ref BytesSent, block.Length);
                }
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            finally
            {
                if (v != null) lock (gate) viewers.Remove(v);
                c.Close();
            }
        }

        static string ReadHeader(Stream s)
        {
            StringBuilder b = new StringBuilder();
            while (b.Length < 16384)
            {
                int x = s.ReadByte();
                if (x < 0) break;
                b.Append((char)x);
                if (x == '\n' && b.Length > 3 && b[b.Length - 3] == '\n') break;
            }
            return b.ToString();
        }

        static void Push(Viewer v, byte[] block)
        {
            if (v.Bytes > MaxQueued) { v.Dropped = true; return; }
            v.Queue.Enqueue(block);
            v.Bytes += block.Length;
        }

        void Publish(byte[] packets, bool keyframe)
        {
            lock (gate)
            {
                if (keyframe) sinceKeyframe.SetLength(0);
                sinceKeyframe.Write(packets, 0, packets.Length);
                foreach (Viewer v in viewers) Push(v, packets);
                Monitor.PulseAll(gate);
            }
        }

        public void Dispose()
        {
            closed = true;
            listener.Stop();
            lock (gate) Monitor.PulseAll(gate);
        }

        // IStream: the encoder only ever writes forward.
        public void Write(byte[] pv, int cb, IntPtr written)
        {
            muxer.Feed(pv, cb);
            position += cb;
            if (written != IntPtr.Zero) Marshal.WriteInt32(written, cb);
        }
        public void Seek(long move, int origin, IntPtr result)
        {
            if (origin == 0) position = move; else if (origin == 1) position += move;
            if (result != IntPtr.Zero) Marshal.WriteInt64(result, position);
        }
        public void Stat(out System.Runtime.InteropServices.ComTypes.STATSTG s, int flag)
        {
            s = new System.Runtime.InteropServices.ComTypes.STATSTG();
            s.type = 2; s.cbSize = position; s.grfMode = 1;
        }
        public void Read(byte[] pv, int cb, IntPtr read) { if (read != IntPtr.Zero) Marshal.WriteInt32(read, 0); }
        public void SetSize(long size) { }
        public void Commit(int flags) { }
        public void Revert() { }
        public void CopyTo(IStream s, long cb, IntPtr r, IntPtr w) { throw new NotImplementedException(); }
        public void LockRegion(long o, long cb, int t) { throw new NotImplementedException(); }
        public void UnlockRegion(long o, long cb, int t) { throw new NotImplementedException(); }
        public void Clone(out IStream s) { throw new NotImplementedException(); }
    }
}
