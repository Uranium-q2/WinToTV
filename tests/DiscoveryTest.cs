// Looks for real TVs on this network, then finds each one again by MAC address alone. Plays nothing.
using System;
using System.Collections.Generic;
namespace WinToTV
{
    static class DiscoveryTest
    {
        [MTAThread]
        static int Main()
        {
            List<Television> list = Television.Find(3500);
            int failed = list.Count == 0 ? 1 : 0;
            foreach (Television tv in list)
            {
                Television again = Television.FindByMac(tv.Mac, new UriBuilder(tv.Location) { Host = "192.0.2.1" }.Uri.AbsoluteUri);
                bool ok = again != null && again.Id == tv.Id;
                Console.WriteLine((ok ? "PASS " : "FAIL ") + tv.Name + " (" + tv.Model + ") found again by MAC");
                if (!ok) failed++;
            }
            Console.WriteLine(list.Count + " TV(s) found");
            return failed;
        }
    }
}
