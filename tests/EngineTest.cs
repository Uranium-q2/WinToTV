// Runs the real capture, encoder and HTTP server against a simulated TV on this PC, then checks what the TV received.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace WinToTV
{
    static class EngineTest
    {
        static int failures;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }

        [MTAThread]
        static int Main(string[] args)
        {
            string file = args[0];
            string requested = null; List<string> actions = new List<string>();
            TcpListener tvServer = new TcpListener(IPAddress.Loopback, 0);
            tvServer.Start();
            int port = ((IPEndPoint)tvServer.LocalEndpoint).Port;
            Thread fake = new Thread(delegate ()
            {
                while (true)
                {
                    using (TcpClient c = tvServer.AcceptTcpClient())
                    {
                        NetworkStream s = c.GetStream(); byte[] b = new byte[65536]; string t = "";
                        while (true)
                        {
                            int n = s.Read(b, 0, b.Length); if (n == 0) break; t += Encoding.UTF8.GetString(b, 0, n);
                            int h = t.IndexOf("\r\n\r\n"); if (h < 0) continue;
                            Match l = Regex.Match(t, @"Content-Length: (\d+)", RegexOptions.IgnoreCase);
                            if (!l.Success || t.Length - h - 4 >= int.Parse(l.Groups[1].Value)) break;
                        }
                        string reply;
                        if (t.StartsWith("GET")) reply = "<root><device><friendlyName>Fake TV</friendlyName><modelName>X</modelName><manufacturer>Test</manufacturer><serviceList><service><serviceType>urn:schemas-upnp-org:service:AVTransport:1</serviceType><controlURL>/ctl</controlURL></service></serviceList></device></root>";
                        else
                        {
                            Match a = Regex.Match(t, "AVTransport:1#(\\w+)"); actions.Add(a.Groups[1].Value);
                            Match u = Regex.Match(t, "<CurrentURI>([^<]+)<"); if (u.Success) requested = u.Groups[1].Value;
                            reply = "<r><CurrentTransportState>PLAYING</CurrentTransportState></r>";
                        }
                        byte[] o = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + reply.Length + "\r\nConnection: close\r\n\r\n" + reply);
                        s.Write(o, 0, o.Length);
                    }
                }
            });
            fake.IsBackground = true; fake.Start();

            StreamOptions op = new StreamOptions { Monitor = System.Windows.Forms.Screen.PrimaryScreen.Bounds };
            if (args.Length > 3) { op.Width = int.Parse(args[1]); op.Height = int.Parse(args[2]); op.Fps = int.Parse(args[3]); }
            Television tv = Television.Describe("http://127.0.0.1:" + port + "/", IPAddress.Loopback);
            Check(tv != null && tv.Name == "Fake TV", "TV description is read");
            using (Streamer s = new Streamer(op, IPAddress.Loopback, IPAddress.Loopback))
            {
                s.Start();
                tv.Play(s.Output.Url);
                Check(requested == s.Output.Url && string.Join(",", actions.ToArray()) == "SetAVTransportURI,Play", "TV is told to play the stream");
                Thread.Sleep(2500);
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(requested); r.Proxy = null; r.ReadWriteTimeout = 5000;
                using (WebResponse a = r.GetResponse()) using (Stream i = a.GetResponseStream()) using (FileStream f = File.Create(file))
                {
                    byte[] b = new byte[65536]; DateTime end = DateTime.UtcNow.AddSeconds(8);
                    while (DateTime.UtcNow < end) { int n = i.Read(b, 0, b.Length); if (n == 0) break; f.Write(b, 0, n); }
                    r.Abort();
                }
                Console.WriteLine("captured fps: " + (s.Frames / s.Elapsed.TotalSeconds).ToString("0.0"));
                Check(s.Error == null, "no engine error " + s.Error);
                Check(s.Frames / s.Elapsed.TotalSeconds > op.Fps * 0.9, "capture keeps up with " + op.Fps + " fps");
            }
            Analyse(File.ReadAllBytes(file));
            Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            return failures;
        }

        static void Analyse(byte[] d)
        {
            int bad = 0, gaps = 0; Dictionary<int, int> cc = new Dictionary<int, int>(), count = new Dictionary<int, int>();
            Dictionary<int, double> first = new Dictionary<int, double>(), last = new Dictionary<int, double>(); string types = ""; int pmt = -1;
            for (int i = 0; i + 188 <= d.Length; i += 188)
            {
                if (d[i] != 0x47) { bad++; continue; }
                int pid = ((d[i + 1] & 31) << 8) | d[i + 2], afc = (d[i + 3] >> 4) & 3, c = d[i + 3] & 15, p = i + 4 + ((afc & 2) != 0 ? 1 + d[i + 4] : 0);
                count[pid] = (count.ContainsKey(pid) ? count[pid] : 0) + 1;
                if ((afc & 1) != 0 && pid != 0 && pid != pmt && pid != 8191) { int o; if (cc.TryGetValue(pid, out o) && ((o + 1) & 15) != c) gaps++; cc[pid] = c; }
                if ((d[i + 1] & 64) == 0) continue;
                if (pid == 0) pmt = ((d[p + 11] & 31) << 8) | d[p + 12];
                else if (pid == pmt && types == "")
                {
                    int q = p + 1, len = ((d[q + 1] & 15) << 8) | d[q + 2], e = q + 3 + len - 4, k = q + 12 + (((d[q + 10] & 15) << 8) | d[q + 11]);
                    while (k < e) { types += d[k].ToString("X2") + " "; k += 5 + (((d[k + 3] & 15) << 8) | d[k + 4]); }
                }
                else if (d[p] == 0 && d[p + 1] == 0 && d[p + 2] == 1 && (d[p + 7] & 128) != 0)
                {
                    long t = ((long)(d[p + 9] & 14) << 29) | ((long)d[p + 10] << 22) | ((long)(d[p + 11] & 254) << 14) | ((long)d[p + 12] << 7) | ((long)d[p + 13] >> 1);
                    if (!first.ContainsKey(pid)) first[pid] = t / 90000.0; last[pid] = t / 90000.0;
                }
            }
            Console.WriteLine("bytes " + d.Length + ", stream types " + types);
            foreach (int pid in first.Keys) Console.WriteLine("pid " + pid + ": " + first[pid].ToString("0.00") + "s to " + last[pid].ToString("0.00") + "s");
            Check(d.Length > 188 * 100 && bad == 0, "valid transport stream packets");
            Check(gaps == 0, "no missing packets (" + gaps + ")");
            Check(types.Contains("1B") && types.Contains("0F"), "H.264 video and AAC audio");
            Check(first.Count == 2, "both tracks carry timestamps");
            List<double> ends = new List<double>(last.Values);
            Check(ends.Count == 2 && Math.Abs(ends[0] - ends[1]) < 0.7, "sound and picture stay together");
        }
    }
}
