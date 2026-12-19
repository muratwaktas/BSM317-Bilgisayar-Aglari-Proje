using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

class LeaseEntry
{
    public string Mac;
    public string Ip;
    public DateTime ExpireUtc;
    public bool Confirmed;
}

class Program
{
    static string localIp = "127.0.0.2";
    static int port = 67;
    static string poolStart = "127.0.0.100";
    static string poolEnd = "127.0.0.150";
    static string subnetMask = "255.255.255.0";
    static string gateway = "127.0.0.1";
    static int leaseTime = 3600;

    static bool running = true;
    static UdpClient udpServer;
    static List<LeaseEntry> leases = new List<LeaseEntry>();
    static object leaseLock = new object();

    static void Main(string[] args)
    {
        LoadConfig("DHCPServer.conf");

        if (args.Length > 0)
        {
            localIp = args[0];
        }

        udpServer = new UdpClient(new IPEndPoint(IPAddress.Any, port));

        Console.WriteLine("DHCP listening on UDP :" + port + " (Pool: " + poolStart + " - " + poolEnd + ")");

        Thread listenThread = new Thread(ListenLoop);
        listenThread.IsBackground = true;
        listenThread.Start();

        while (running)
        {
            Console.Write(">");
            string line = Console.ReadLine();
            if (line == null)
            {
                break;
            }

            line = line.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line == "show ip")
            {
                Console.WriteLine(localIp);
            }
            else if (line == "echo")
            {
                Console.WriteLine("");
            }
            else if (line.StartsWith("echo "))
            {
                Console.WriteLine(line.Substring(5));
            }
            else if (line == "show leases")
            {
                ShowLeases();
            }
            else if (line == "exit" || line == "quit")
            {
                running = false;
                udpServer.Close();
            }
            else
            {
                Console.WriteLine("Unknown command");
            }
        }
    }

    static void LoadConfig(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || !line.Contains("="))
            {
                continue;
            }

            int idx = line.IndexOf('=');
            string key = line.Substring(0, idx).Trim().ToLower();
            string val = line.Substring(idx + 1).Trim();

            if (key == "ip")
            {
                localIp = val;
            }
            else if (key == "pool_start")
            {
                poolStart = val;
            }
            else if (key == "pool_end")
            {
                poolEnd = val;
            }
            else if (key == "lease_time")
            {
                int lt;
                if (int.TryParse(val, out lt))
                {
                    leaseTime = lt;
                }
            }
        }
    }

    static void PrintEvent(string text)
    {
        Console.WriteLine();
        Console.WriteLine(text);
        Console.Write(">");
    }

    static void ShowLeases()
    {
        lock (leaseLock)
        {
            CleanExpiredLeases();
            int count = 0;
            for (int i = 0; i < leases.Count; i++)
            {
                if (leases[i].Confirmed)
                {
                    Console.WriteLine(leases[i].Mac + " -> " + leases[i].Ip + " (UTC exp: " + leases[i].ExpireUtc.ToString("HH:mm:ss") + ")");
                    count++;
                }
            }
            if (count == 0)
            {
                Console.WriteLine("No active leases.");
            }
        }
    }

    static void CleanExpiredLeases()
    {
        DateTime now = DateTime.UtcNow;
        for (int i = leases.Count - 1; i >= 0; i--)
        {
            if (leases[i].ExpireUtc <= now)
            {
                leases.RemoveAt(i);
            }
        }
    }

    static void ListenLoop()
    {
        while (running)
        {
            try
            {
                IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = udpServer.Receive(ref remoteEP);
                HandleDhcpPacket(data, remoteEP);
            }
            catch
            {
                if (!running)
                {
                    break;
                }
            }
        }
    }

    static void HandleDhcpPacket(byte[] packet, IPEndPoint remoteEP)
    {
        if (packet == null || packet.Length < 240)
        {
            return;
        }

        if (packet[0] != 1)
        {
            return;
        }

        if (packet[236] != 99 || packet[237] != 130 || packet[238] != 83 || packet[239] != 99)
        {
            return;
        }

        byte[] macBytes = new byte[6];
        Array.Copy(packet, 28, macBytes, 0, 6);
        string mac = FormatMac(macBytes);

        byte[] ciaddrBytes = new byte[4];
        Array.Copy(packet, 12, ciaddrBytes, 0, 4);
        string ciaddr = new IPAddress(ciaddrBytes).ToString();

        int msgType = 0;
        string requestedIp = null;

        int pos = 240;
        while (pos < packet.Length)
        {
            byte optCode = packet[pos];
            if (optCode == 255)
            {
                break;
            }
            if (optCode == 0)
            {
                pos++;
                continue;
            }
            if (pos + 1 >= packet.Length)
            {
                break;
            }
            int optLen = packet[pos + 1];
            if (pos + 2 + optLen > packet.Length)
            {
                break;
            }

            if (optCode == 53 && optLen == 1)
            {
                msgType = packet[pos + 2];
            }
            else if (optCode == 50 && optLen == 4)
            {
                byte[] reqBytes = new byte[4];
                Array.Copy(packet, pos + 2, reqBytes, 0, 4);
                requestedIp = new IPAddress(reqBytes).ToString();
            }

            pos += 2 + optLen;
        }

        if (msgType == 1)
        {
            string offeredIp = AllocateIpForDiscover(mac);
            if (offeredIp == null)
            {
                return;
            }

            byte[] reply = BuildDhcpReply(packet, 2, offeredIp);
            udpServer.Send(reply, reply.Length, remoteEP);
            PrintEvent("DHCPDISCOVER from " + mac + " -> DHCPOFFER " + offeredIp);
        }
        else if (msgType == 3)
        {
            string targetIp = requestedIp;
            if (targetIp == null && ciaddr != "0.0.0.0")
            {
                targetIp = ciaddr;
            }

            string assignedIp = ConfirmLeaseForRequest(mac, targetIp);
            if (assignedIp == null)
            {
                return;
            }

            byte[] reply = BuildDhcpReply(packet, 5, assignedIp);
            udpServer.Send(reply, reply.Length, remoteEP);
            PrintEvent("DHCPREQUEST from " + mac + " -> DHCPACK " + assignedIp + " (" + leaseTime + "s)");
        }
        else if (msgType == 7)
        {
            string releasedIp = ReleaseLease(mac, ciaddr);
            if (releasedIp != null)
            {
                PrintEvent("DHCPRELEASE from " + mac + " -> Released " + releasedIp);
            }
        }
    }

    static string AllocateIpForDiscover(string mac)
    {
        lock (leaseLock)
        {
            CleanExpiredLeases();

            for (int i = 0; i < leases.Count; i++)
            {
                if (leases[i].Mac == mac)
                {
                    if (!leases[i].Confirmed)
                    {
                        leases[i].ExpireUtc = DateTime.UtcNow.AddSeconds(60);
                    }
                    return leases[i].Ip;
                }
            }

            uint startVal = IpToUint(poolStart);
            uint endVal = IpToUint(poolEnd);

            for (uint cur = startVal; cur <= endVal; cur++)
            {
                string candidate = UintToIp(cur);
                bool used = false;
                for (int i = 0; i < leases.Count; i++)
                {
                    if (leases[i].Ip == candidate)
                    {
                        used = true;
                        break;
                    }
                }

                if (!used)
                {
                    LeaseEntry entry = new LeaseEntry();
                    entry.Mac = mac;
                    entry.Ip = candidate;
                    entry.Confirmed = false;
                    entry.ExpireUtc = DateTime.UtcNow.AddSeconds(60);
                    leases.Add(entry);
                    return candidate;
                }
            }

            return null;
        }
    }

    static string ConfirmLeaseForRequest(string mac, string targetIp)
    {
        lock (leaseLock)
        {
            CleanExpiredLeases();

            LeaseEntry existing = null;
            for (int i = 0; i < leases.Count; i++)
            {
                if (leases[i].Mac == mac)
                {
                    existing = leases[i];
                    break;
                }
            }

            if (targetIp == null && existing != null)
            {
                targetIp = existing.Ip;
            }

            if (targetIp == null)
            {
                return null;
            }

            uint val = IpToUint(targetIp);
            if (val < IpToUint(poolStart) || val > IpToUint(poolEnd))
            {
                return null;
            }

            for (int i = 0; i < leases.Count; i++)
            {
                if (leases[i].Ip == targetIp && leases[i].Mac != mac)
                {
                    return null;
                }
            }

            if (existing == null)
            {
                existing = new LeaseEntry();
                existing.Mac = mac;
                leases.Add(existing);
            }

            existing.Ip = targetIp;
            existing.Confirmed = true;
            existing.ExpireUtc = DateTime.UtcNow.AddSeconds(leaseTime);
            return targetIp;
        }
    }

    static string ReleaseLease(string mac, string ciaddr)
    {
        lock (leaseLock)
        {
            for (int i = leases.Count - 1; i >= 0; i--)
            {
                if (leases[i].Mac == mac || (ciaddr != "0.0.0.0" && leases[i].Ip == ciaddr))
                {
                    string ip = leases[i].Ip;
                    leases.RemoveAt(i);
                    return ip;
                }
            }
            return null;
        }
    }

    static byte[] BuildDhcpReply(byte[] request, byte dhcpMessageType, string yiaddrText)
    {
        byte[] reply = new byte[300];
        reply[0] = 2;
        reply[1] = 1;
        reply[2] = 6;
        reply[3] = 0;

        Array.Copy(request, 4, reply, 4, 4);

        byte[] yiaddr = IPAddress.Parse(yiaddrText).GetAddressBytes();
        Array.Copy(yiaddr, 0, reply, 16, 4);

        byte[] siaddr = IPAddress.Parse(localIp).GetAddressBytes();
        Array.Copy(siaddr, 0, reply, 20, 4);

        Array.Copy(request, 28, reply, 28, 16);

        reply[236] = 99;
        reply[237] = 130;
        reply[238] = 83;
        reply[239] = 99;

        int pos = 240;

        reply[pos++] = 53;
        reply[pos++] = 1;
        reply[pos++] = dhcpMessageType;

        reply[pos++] = 54;
        reply[pos++] = 4;
        Array.Copy(siaddr, 0, reply, pos, 4);
        pos += 4;

        if (dhcpMessageType == 2 || dhcpMessageType == 5)
        {
            reply[pos++] = 51;
            reply[pos++] = 4;
            reply[pos++] = (byte)((leaseTime >> 24) & 0xFF);
            reply[pos++] = (byte)((leaseTime >> 16) & 0xFF);
            reply[pos++] = (byte)((leaseTime >> 8) & 0xFF);
            reply[pos++] = (byte)(leaseTime & 0xFF);

            byte[] maskBytes = IPAddress.Parse(subnetMask).GetAddressBytes();
            reply[pos++] = 1;
            reply[pos++] = 4;
            Array.Copy(maskBytes, 0, reply, pos, 4);
            pos += 4;

            byte[] gwBytes = IPAddress.Parse(gateway).GetAddressBytes();
            reply[pos++] = 3;
            reply[pos++] = 4;
            Array.Copy(gwBytes, 0, reply, pos, 4);
            pos += 4;
        }

        reply[pos++] = 255;

        byte[] result = new byte[pos];
        Array.Copy(reply, 0, result, 0, pos);
        return result;
    }

    static uint IpToUint(string ipText)
    {
        byte[] b = IPAddress.Parse(ipText).GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    static string UintToIp(uint val)
    {
        byte b0 = (byte)((val >> 24) & 0xFF);
        byte b1 = (byte)((val >> 16) & 0xFF);
        byte b2 = (byte)((val >> 8) & 0xFF);
        byte b3 = (byte)(val & 0xFF);
        return b0 + "." + b1 + "." + b2 + "." + b3;
    }

    static string FormatMac(byte[] mac)
    {
        return string.Format("{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}", mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
    }
}
