using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class DnsRecord
{
    public string Type;
    public string Name;
    public string Value;
}

class Program
{
    static string localIp = "127.0.0.3";
    static int port = 53;
    static bool running = true;
    static UdpClient udpServer;
    static List<DnsRecord> records = new List<DnsRecord>();

    static void Main(string[] args)
    {
        LoadConfig("DNSServer.conf");

        if (args.Length > 0)
        {
            localIp = args[0];
        }

        udpServer = new UdpClient(new IPEndPoint(IPAddress.Parse(localIp), port));

        Console.WriteLine("DNS listening on " + localIp + ":" + port);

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
            else if (key == "a" || key == "ns")
            {
                string[] parts = val.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    DnsRecord rec = new DnsRecord();
                    rec.Type = key.ToUpper();
                    rec.Name = NormalizeDomain(parts[0]);
                    rec.Value = NormalizeDomain(parts[1]);
                    records.Add(rec);
                }
            }
        }
    }

    static string NormalizeDomain(string text)
    {
        text = text.Trim();
        if (text.EndsWith("."))
        {
            text = text.Substring(0, text.Length - 1);
        }
        return text;
    }

    static void PrintEvent(string text)
    {
        Console.WriteLine();
        Console.WriteLine(text);
        Console.Write(">");
    }

    static void ListenLoop()
    {
        while (running)
        {
            try
            {
                IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = udpServer.Receive(ref remoteEP);
                HandleDnsQuery(data, remoteEP);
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

    static void HandleDnsQuery(byte[] req, IPEndPoint remoteEP)
    {
        if (req == null || req.Length < 12)
        {
            return;
        }

        int qdCount = (req[4] << 8) | req[5];
        if (qdCount < 1)
        {
            return;
        }

        int pos = 12;
        string qname = ReadDomainName(req, ref pos);
        if (qname == null || pos + 4 > req.Length)
        {
            return;
        }

        int qtype = (req[pos] << 8) | req[pos + 1];
        int questionEnd = pos + 4;

        string lookupType = "";
        if (qtype == 1)
        {
            lookupType = "A";
        }
        else if (qtype == 2)
        {
            lookupType = "NS";
        }

        List<DnsRecord> answers = new List<DnsRecord>();
        List<DnsRecord> additionals = new List<DnsRecord>();

        for (int i = 0; i < records.Count; i++)
        {
            if (lookupType.Length > 0 && records[i].Type == lookupType && string.Equals(records[i].Name, qname, StringComparison.OrdinalIgnoreCase))
            {
                answers.Add(records[i]);
            }
        }

        if (lookupType == "NS")
        {
            for (int i = 0; i < answers.Count; i++)
            {
                string nsHost = answers[i].Value;
                for (int j = 0; j < records.Count; j++)
                {
                    if (records[j].Type == "A" && string.Equals(records[j].Name, nsHost, StringComparison.OrdinalIgnoreCase))
                    {
                        additionals.Add(records[j]);
                    }
                }
            }
        }

        int rcode = answers.Count > 0 ? 0 : 3;

        byte[] response = BuildDnsResponse(req, questionEnd, rcode, answers, additionals);
        udpServer.Send(response, response.Length, remoteEP);

        string qtypeLabel = lookupType.Length > 0 ? lookupType : ("QTYPE" + qtype);
        if (answers.Count > 0)
        {
            PrintEvent("DNS query from " + remoteEP.ToString() + ": " + qtypeLabel + " " + qname + " -> " + answers[0].Value + " (" + answers.Count + " ans)");
        }
        else
        {
            PrintEvent("DNS query from " + remoteEP.ToString() + ": " + qtypeLabel + " " + qname + "->NXDOMAIN (0 ans)");
        }
    }

    static byte[] BuildDnsResponse(byte[] req, int questionEnd, int rcode, List<DnsRecord> answers, List<DnsRecord> additionals)
    {
        MemoryStream ms = new MemoryStream();

        ms.WriteByte(req[0]);
        ms.WriteByte(req[1]);

        byte flagHigh = (byte)(0x84 | (req[2] & 0x01));
        byte flagLow = (byte)(rcode & 0x0F);
        ms.WriteByte(flagHigh);
        ms.WriteByte(flagLow);

        WriteUInt16(ms, 1);
        WriteUInt16(ms, answers.Count);
        WriteUInt16(ms, 0);
        WriteUInt16(ms, additionals.Count);

        ms.Write(req, 12, questionEnd - 12);

        for (int i = 0; i < answers.Count; i++)
        {
            WriteResourceRecord(ms, answers[i]);
        }

        for (int i = 0; i < additionals.Count; i++)
        {
            WriteResourceRecord(ms, additionals[i]);
        }

        return ms.ToArray();
    }

    static void WriteResourceRecord(MemoryStream ms, DnsRecord rec)
    {
        byte[] nameBytes = EncodeDomainName(rec.Name);
        ms.Write(nameBytes, 0, nameBytes.Length);

        int typeCode = rec.Type == "NS" ? 2 : 1;

        WriteUInt16(ms, typeCode);
        WriteUInt16(ms, 1);
        WriteUInt32(ms, 300);

        byte[] rdata;
        if (rec.Type == "A")
        {
            rdata = IPAddress.Parse(rec.Value).GetAddressBytes();
        }
        else
        {
            rdata = EncodeDomainName(rec.Value);
        }

        WriteUInt16(ms, rdata.Length);
        ms.Write(rdata, 0, rdata.Length);
    }

    static string ReadDomainName(byte[] buf, ref int pos)
    {
        List<string> labels = new List<string>();
        int cur = pos;

        while (cur < buf.Length)
        {
            int len = buf[cur];
            if (len == 0)
            {
                pos = cur + 1;
                break;
            }

            cur++;
            if (cur + len > buf.Length)
            {
                return null;
            }

            string label = Encoding.ASCII.GetString(buf, cur, len);
            labels.Add(label);
            cur += len;
        }

        return string.Join(".", labels.ToArray());
    }

    static byte[] EncodeDomainName(string domain)
    {
        MemoryStream ms = new MemoryStream();
        string clean = NormalizeDomain(domain);
        if (clean.Length > 0)
        {
            string[] parts = clean.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                byte[] bytes = Encoding.ASCII.GetBytes(parts[i]);
                ms.WriteByte((byte)bytes.Length);
                ms.Write(bytes, 0, bytes.Length);
            }
        }
        ms.WriteByte(0);
        return ms.ToArray();
    }

    static void WriteUInt16(MemoryStream ms, int val)
    {
        ms.WriteByte((byte)((val >> 8) & 0xFF));
        ms.WriteByte((byte)(val & 0xFF));
    }

    static void WriteUInt32(MemoryStream ms, int val)
    {
        ms.WriteByte((byte)((val >> 24) & 0xFF));
        ms.WriteByte((byte)((val >> 16) & 0xFF));
        ms.WriteByte((byte)((val >> 8) & 0xFF));
        ms.WriteByte((byte)(val & 0xFF));
    }
}
