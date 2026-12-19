using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

class Program
{
    static string localIp = "127.0.0.9";
    static string serverIp = "127.0.0.5";
    static int serverPort = 5514;

    static void Main(string[] args)
    {
        if (File.Exists("LoggerHost.conf"))
        {
            foreach (string raw in File.ReadAllLines("LoggerHost.conf"))
            {
                string[] p = raw.Split('=');
                if (p.Length != 2) continue;
                string k = p[0].Trim().ToLower(), v = p[1].Trim();
                if (k == "ip") localIp = v;
                else if (k == "server_ip") serverIp = v;
                else if (k == "server_port") serverPort = int.Parse(v);
            }
        }
        if (args.Length > 0) localIp = args[0];

        Console.WriteLine("LoggerHost starting. IP=" + localIp + ", LogServer=" + serverIp + ":" + serverPort);
        SendLog("LoggerHost (" + localIp + ") starting.");

        while (true)
        {
            Console.Write("> ");
            string line = Console.ReadLine();
            if (line == null) break;
            line = line.Trim();
            if (line == "") continue;

            if (line == "show ip")
            {
                SendLog("source=CONSOLE cmd=show_ip");
                Console.WriteLine("IP: " + localIp);
            }
            else if (line == "echo" || line.StartsWith("echo "))
            {
                SendLog("source=CONSOLE cmd=" + line);
                Console.WriteLine(line.Length > 4 ? line.Substring(5) : "");
            }
            else if (line.StartsWith("log "))
            {
                SendLog("source=CONSOLE event=" + line.Substring(4).Trim());
                Console.WriteLine("Log sent.");
            }
            else if (line == "exit" || line == "quit")
            {
                SendLog("source=CONSOLE cmd=" + line);
                SendLog("LoggerHost (" + localIp + ") exiting");
                Console.WriteLine("exiting...");
                break;
            }
            else Console.WriteLine("Unknown command");
        }
    }

    static void SendLog(string text)
    {
        try
        {
            using (UdpClient client = new UdpClient(new IPEndPoint(IPAddress.Parse(localIp), 0)))
            {
                byte[] data = Encoding.UTF8.GetBytes(text);
                client.Send(data, data.Length, serverIp, serverPort);
            }
        }
        catch { }
    }
}
