using System;
using System.Net;
using System.Net.Sockets;

class Program
{
    static string localIp = "0.0.0.0";
    static string subnetMask = "0.0.0.0";
    static string gateway = "0.0.0.0";
    static string dhcpServerIp = "127.255.255.255";
    static int dhcpServerPort = 67;
    static byte[] macBytes = new byte[6];
    static Random rng = new Random();

    static void Main(string[] args)
    {
        if (args.Length > 0)
        {
            if (!TryParseMac(args[0], out macBytes))
            {
                GenerateRandomMac();
            }
        }
        else
        {
            GenerateRandomMac();
        }

        bool running = true;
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
            else if (line == "dhcp")
            {
                RunDhcpDiscoverAndRequest();
            }
            else if (line == "dhcp renew")
            {
                RunDhcpRenew();
            }
            else if (line == "dhcp release")
            {
                RunDhcpRelease();
            }
            else if (line == "exit" || line == "quit")
            {
                running = false;
            }
            else
            {
                Console.WriteLine("Unknown command");
            }
        }
    }

    static void GenerateRandomMac()
    {
        macBytes = new byte[6];
        rng.NextBytes(macBytes);
        macBytes[0] = (byte)((macBytes[0] & 0xFE) | 0x02);
    }

    static bool TryParseMac(string text, out byte[] result)
    {
        result = new byte[6];
        string[] parts = text.Replace('-', ':').Split(':');
        if (parts.Length != 6)
        {
            return false;
        }

        for (int i = 0; i < 6; i++)
        {
            byte val;
            if (!byte.TryParse(parts[i], System.Globalization.NumberStyles.HexNumber, null, out val))
            {
                return false;
            }
            result[i] = val;
        }
        return true;
    }

    static void RunDhcpDiscoverAndRequest()
    {
        UdpClient client = new UdpClient(0);
        client.EnableBroadcast = true;
        client.Client.ReceiveTimeout = 3000;

        try
        {
            byte[] xid = new byte[4];
            rng.NextBytes(xid);

            byte[] discover = BuildDhcpRequestPacket(1, xid, "0.0.0.0", null, null);
            IPEndPoint broadcastEP = new IPEndPoint(IPAddress.Parse("127.255.255.255"), dhcpServerPort);
            client.Send(discover, discover.Length, broadcastEP);

            IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
            byte[] offer = client.Receive(ref remoteEP);

            int offerType;
            string offeredIp;
            string mask;
            string gw;
            string srvIp;
            if (!ParseDhcpReply(offer, xid, out offerType, out offeredIp, out mask, out gw, out srvIp) || offerType != 2)
            {
                Console.WriteLine("DHCP offer failed.");
                return;
            }

            if (srvIp == null)
            {
                srvIp = remoteEP.Address.ToString();
            }

            byte[] request = BuildDhcpRequestPacket(3, xid, "0.0.0.0", offeredIp, srvIp);
            client.Send(request, request.Length, broadcastEP);

            byte[] ack = client.Receive(ref remoteEP);
            int ackType;
            string assignedIp;
            string ackMask;
            string ackGw;
            string ackSrv;
            if (!ParseDhcpReply(ack, xid, out ackType, out assignedIp, out ackMask, out ackGw, out ackSrv) || ackType != 5)
            {
                Console.WriteLine("DHCP request rejected.");
                return;
            }

            localIp = assignedIp;
            subnetMask = ackMask != null ? ackMask : "255.255.255.0";
            gateway = ackGw != null ? ackGw : "127.0.0.1";
            dhcpServerIp = ackSrv != null ? ackSrv : srvIp;

            Console.WriteLine("Assigned IP: " + localIp + " / Mask: " + subnetMask + " / GW: " + gateway);
        }
        catch
        {
            Console.WriteLine("DHCP server did not respond.");
        }
        finally
        {
            client.Close();
        }
    }

    static void RunDhcpRenew()
    {
        if (localIp == "0.0.0.0")
        {
            Console.WriteLine("No active IP address to renew.");
            return;
        }

        UdpClient client = new UdpClient(0);
        client.EnableBroadcast = true;
        client.Client.ReceiveTimeout = 3000;

        try
        {
            byte[] xid = new byte[4];
            rng.NextBytes(xid);

            byte[] request = BuildDhcpRequestPacket(3, xid, localIp, null, null);
            IPEndPoint targetEP = new IPEndPoint(IPAddress.Parse(dhcpServerIp), dhcpServerPort);
            client.Send(request, request.Length, targetEP);

            IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
            byte[] ack = client.Receive(ref remoteEP);

            int ackType;
            string assignedIp;
            string ackMask;
            string ackGw;
            string ackSrv;
            if (!ParseDhcpReply(ack, xid, out ackType, out assignedIp, out ackMask, out ackGw, out ackSrv) || ackType != 5)
            {
                Console.WriteLine("DHCP renew failed.");
                return;
            }

            localIp = assignedIp;
            if (ackMask != null)
            {
                subnetMask = ackMask;
            }
            if (ackGw != null)
            {
                gateway = ackGw;
            }

            Console.WriteLine("Renewed IP: " + localIp + " / Mask: " + subnetMask + " / GW: " + gateway);
        }
        catch
        {
            Console.WriteLine("DHCP server did not respond.");
        }
        finally
        {
            client.Close();
        }
    }

    static void RunDhcpRelease()
    {
        if (localIp == "0.0.0.0")
        {
            Console.WriteLine("No active IP address to release.");
            return;
        }

        UdpClient client = new UdpClient(0);
        client.EnableBroadcast = true;

        try
        {
            byte[] xid = new byte[4];
            rng.NextBytes(xid);

            string srv = dhcpServerIp != "127.255.255.255" ? dhcpServerIp : null;
            byte[] release = BuildDhcpRequestPacket(7, xid, localIp, null, srv);
            IPEndPoint targetEP = new IPEndPoint(IPAddress.Parse(dhcpServerIp), dhcpServerPort);
            client.Send(release, release.Length, targetEP);

            string oldIp = localIp;
            localIp = "0.0.0.0";
            subnetMask = "0.0.0.0";
            gateway = "0.0.0.0";
            Console.WriteLine("Released IP: " + oldIp);
        }
        catch
        {
            Console.WriteLine("DHCP release failed.");
        }
        finally
        {
            client.Close();
        }
    }

    static byte[] BuildDhcpRequestPacket(byte msgType, byte[] xid, string ciaddrText, string requestedIp, string serverIp)
    {
        byte[] packet = new byte[300];
        packet[0] = 1;
        packet[1] = 1;
        packet[2] = 6;
        packet[3] = 0;

        Array.Copy(xid, 0, packet, 4, 4);

        byte[] ciaddr = IPAddress.Parse(ciaddrText).GetAddressBytes();
        Array.Copy(ciaddr, 0, packet, 12, 4);

        Array.Copy(macBytes, 0, packet, 28, 6);

        packet[236] = 99;
        packet[237] = 130;
        packet[238] = 83;
        packet[239] = 99;

        int pos = 240;

        packet[pos++] = 53;
        packet[pos++] = 1;
        packet[pos++] = msgType;

        if (requestedIp != null)
        {
            byte[] reqBytes = IPAddress.Parse(requestedIp).GetAddressBytes();
            packet[pos++] = 50;
            packet[pos++] = 4;
            Array.Copy(reqBytes, 0, packet, pos, 4);
            pos += 4;
        }

        if (serverIp != null)
        {
            byte[] srvBytes = IPAddress.Parse(serverIp).GetAddressBytes();
            packet[pos++] = 54;
            packet[pos++] = 4;
            Array.Copy(srvBytes, 0, packet, pos, 4);
            pos += 4;
        }

        packet[pos++] = 255;

        byte[] result = new byte[pos];
        Array.Copy(packet, 0, result, 0, pos);
        return result;
    }

    static bool ParseDhcpReply(byte[] packet, byte[] expectedXid, out int msgType, out string yiaddr, out string mask, out string gw, out string srvIp)
    {
        msgType = 0;
        yiaddr = null;
        mask = null;
        gw = null;
        srvIp = null;

        if (packet == null || packet.Length < 240 || packet[0] != 2)
        {
            return false;
        }

        for (int i = 0; i < 4; i++)
        {
            if (packet[4 + i] != expectedXid[i])
            {
                return false;
            }
        }

        if (packet[236] != 99 || packet[237] != 130 || packet[238] != 83 || packet[239] != 99)
        {
            return false;
        }

        byte[] yiBytes = new byte[4];
        Array.Copy(packet, 16, yiBytes, 0, 4);
        yiaddr = new IPAddress(yiBytes).ToString();

        int pos = 240;
        while (pos < packet.Length)
        {
            byte code = packet[pos];
            if (code == 255)
            {
                break;
            }
            if (code == 0)
            {
                pos++;
                continue;
            }
            if (pos + 1 >= packet.Length)
            {
                break;
            }
            int len = packet[pos + 1];
            if (pos + 2 + len > packet.Length)
            {
                break;
            }

            if (code == 53 && len == 1)
            {
                msgType = packet[pos + 2];
            }
            else if (code == 1 && len == 4)
            {
                byte[] b = new byte[4];
                Array.Copy(packet, pos + 2, b, 0, 4);
                mask = new IPAddress(b).ToString();
            }
            else if (code == 3 && len == 4)
            {
                byte[] b = new byte[4];
                Array.Copy(packet, pos + 2, b, 0, 4);
                gw = new IPAddress(b).ToString();
            }
            else if (code == 54 && len == 4)
            {
                byte[] b = new byte[4];
                Array.Copy(packet, pos + 2, b, 0, 4);
                srvIp = new IPAddress(b).ToString();
            }

            pos += 2 + len;
        }

        return true;
    }
}
