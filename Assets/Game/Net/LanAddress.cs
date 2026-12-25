using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Riftbound
{
    internal static class LanAddress
    {
        public const ushort DefaultPort = 7777;

        public static string[] Available()
        {
            var candidates = new SortedSet<string>();
            foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (!IsLocalAdapter(adapter))
                    continue;

                foreach (var address in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(address.Address))
                        candidates.Add(address.Address.ToString());
                }
            }

            var sorted = new string[candidates.Count];
            candidates.CopyTo(sorted);
            return sorted;
        }

        public static string NormalizeIPv4(string address)
        {
            string[] parts = address.Trim().Split('.');
            if (parts.Length != 4)
                return null;

            var octets = new byte[4];
            for (int i = 0; i < octets.Length; i++)
            {
                if (!byte.TryParse(parts[i], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out octets[i]))
                    return null;
            }

            if (octets[0] == 0 || octets[0] >= 224)
                return null;

            return new IPAddress(octets).ToString();
        }

        private static bool IsLocalAdapter(NetworkInterface adapter) =>
            adapter.OperationalStatus == OperationalStatus.Up &&
            (adapter.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                adapter.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet);
    }
}
