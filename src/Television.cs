using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace WinToTV
{
    /// <summary>A TV on the home network that can play a video address (a DLNA media renderer).</summary>
    sealed class Television
    {
        const string Transport = "urn:schemas-upnp-org:service:AVTransport:1";
        const string Connections = "urn:schemas-upnp-org:service:ConnectionManager:1";
        public string Name, Model, Maker, ControlUrl, Id, Location, Mac;
        public IPAddress Address, LocalAddress;

        /// <summary>Asks every active network adapter, so a VPN cannot swallow the search.</summary>
        public static List<Television> Find(int milliseconds)
        {
            List<Task<List<Television>>> jobs = new List<Task<List<Television>>>();
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation u in n.GetIPProperties().UnicastAddresses)
                {
                    if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    IPAddress local = u.Address;
                    jobs.Add(Task.Factory.StartNew(delegate () { return FindFrom(local, milliseconds); }, TaskCreationOptions.LongRunning));
                }
            }
            Dictionary<string, Television> found = new Dictionary<string, Television>();
            foreach (Task<List<Television>> job in jobs)
                foreach (Television tv in job.Result) found[tv.ControlUrl] = tv;
            List<Television> list = new List<Television>(found.Values);
            list.Sort(delegate (Television a, Television b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        /// <summary>Finds a TV used before by its MAC address, whatever IP address the router gave it today.</summary>
        public static Television FindByMac(string mac, string lastLocation)
        {
            IPAddress local;
            IPAddress address = Neighbours.Locate(mac, out local);
            if (address == null) return null;
            UriBuilder b = new UriBuilder(lastLocation);
            b.Host = address.ToString();
            try { return Describe(b.Uri.AbsoluteUri, local); }
            catch (WebException) { return null; }
            catch (System.Xml.XmlException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        static List<Television> FindFrom(IPAddress local, int milliseconds)
        {
            HashSet<string> places = new HashSet<string>();
            try
            {
                using (UdpClient udp = new UdpClient(new IPEndPoint(local, 0)))
                {
                    byte[] q = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n\r\n");
                    for (int i = 0; i < 3; i++) udp.Send(q, q.Length, "239.255.255.250", 1900);
                    DateTime end = DateTime.UtcNow.AddMilliseconds(milliseconds);
                    while (true)
                    {
                        int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                        if (left <= 0) break;
                        udp.Client.ReceiveTimeout = left;
                        IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                        string answer = Encoding.UTF8.GetString(udp.Receive(ref from));
                        Match m = Regex.Match(answer, @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                        Uri uri;
                        // The description must come from the device that answered.
                        if (m.Success && Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out uri) && uri.Scheme == "http" && uri.Host == from.Address.ToString())
                            places.Add(uri.AbsoluteUri);
                    }
                }
            }
            catch (SocketException) { }
            List<Television> list = new List<Television>();
            foreach (string place in places)
            {
                try { Television tv = Describe(place, local); if (tv != null) list.Add(tv); }
                catch (WebException) { }
                catch (System.Xml.XmlException) { }
                catch (IOException) { }
                catch (InvalidOperationException) { }
            }
            return list;
        }

        public static Television Describe(string location, IPAddress local)
        {
            HttpWebRequest r = NewRequest(location);
            XDocument d;
            using (WebResponse a = r.GetResponse()) using (Stream s = a.GetResponseStream()) d = XDocument.Load(s);
            Uri place = new Uri(location);
            foreach (XElement service in d.Descendants())
            {
                if (service.Name.LocalName != "service" || Text(service, "serviceType") != Transport) continue;
                XElement device = service.Parent.Parent;
                Television tv = new Television();
                tv.Name = Text(device, "friendlyName");
                tv.Model = Text(device, "modelName");
                tv.Maker = Text(device, "manufacturer");
                Uri control = new Uri(place, Text(service, "controlURL"));
                if (control.Host != place.Host) return null;
                tv.ControlUrl = control.AbsoluteUri;
                tv.Address = IPAddress.Parse(place.Host);
                tv.LocalAddress = local;
                tv.Id = Text(device, "UDN");
                tv.Location = location;
                tv.Mac = Neighbours.MacOf(tv.Address);
                // Speakers are renderers too: keep only devices that accept video.
                foreach (XElement other in service.Parent.Elements())
                    if (Text(other, "serviceType") == Connections && !Post(new Uri(place, Text(other, "controlURL")).AbsoluteUri, Connections, "GetProtocolInfo", "").Contains(":video/")) return null;
                return tv;
            }
            return null;
        }

        static string Text(XElement parent, string name)
        {
            foreach (XElement e in parent.Elements()) if (e.Name.LocalName == name) return e.Value.Trim();
            return "";
        }

        static HttpWebRequest NewRequest(string url)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.Proxy = null;
            r.Timeout = 8000;
            r.ReadWriteTimeout = 8000;
            r.KeepAlive = false;
            return r;
        }

        public void Play(string url)
        {
            string info = "http-get:*:video/mpeg:" + Broadcaster.Features;
            string didl = "<DIDL-Lite xmlns=\"urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:upnp=\"urn:schemas-upnp-org:metadata-1-0/upnp/\">" +
                "<item id=\"0\" parentID=\"-1\" restricted=\"1\"><dc:title>PC screen</dc:title><upnp:class>object.item.videoItem</upnp:class>" +
                "<res protocolInfo=\"" + info + "\">" + url + "</res></item></DIDL-Lite>";
            Call("SetAVTransportURI", "<CurrentURI>" + url + "</CurrentURI><CurrentURIMetaData>" + SecurityElement.Escape(didl) + "</CurrentURIMetaData>");
            Call("Play", "<Speed>1</Speed>");
        }

        public void Stop() { Call("Stop", ""); }

        public string State()
        {
            Match m = Regex.Match(Call("GetTransportInfo", ""), "<CurrentTransportState>([^<]*)<");
            return m.Success ? m.Groups[1].Value : "";
        }

        string Call(string action, string arguments)
        {
            return Post(ControlUrl, Transport, action, "<InstanceID>0</InstanceID>" + arguments);
        }

        static string Post(string url, string service, string action, string arguments)
        {
            string body = "<?xml version=\"1.0\" encoding=\"utf-8\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>" +
                "<u:" + action + " xmlns:u=\"" + service + "\">" + arguments + "</u:" + action + "></s:Body></s:Envelope>";
            byte[] data = Encoding.UTF8.GetBytes(body);
            HttpWebRequest r = NewRequest(url);
            r.Method = "POST";
            r.ContentType = "text/xml; charset=\"utf-8\"";
            r.Headers["SOAPACTION"] = "\"" + service + "#" + action + "\"";
            r.ServicePoint.Expect100Continue = false;
            using (Stream s = r.GetRequestStream()) s.Write(data, 0, data.Length);
            try
            {
                using (WebResponse a = r.GetResponse()) using (StreamReader s = new StreamReader(a.GetResponseStream())) return s.ReadToEnd();
            }
            catch (WebException e)
            {
                if (e.Response == null) throw;
                string text;
                using (StreamReader s = new StreamReader(e.Response.GetResponseStream())) text = s.ReadToEnd();
                Match m = Regex.Match(text, "<errorDescription>([^<]*)<");
                throw new InvalidOperationException("The TV refused the request" + (m.Success ? ": " + m.Groups[1].Value : "."), e);
            }
        }
    }
}
