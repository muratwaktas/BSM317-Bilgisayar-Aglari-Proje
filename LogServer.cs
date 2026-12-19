using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class Program
{
    static string localIp = "127.0.0.5";
    static int port = 5514;
    static int maxLogs = 100;
    static bool running = true;
    static UdpClient udp;
    static List<string> logs = new List<string>();

    static void Main(string[] args)
    {
        if (File.Exists("LogServer.conf"))
        {
            foreach (string raw in File.ReadAllLines("LogServer.conf"))
            {
                string[] p = raw.Split('=');
                if (p.Length != 2) continue;
                string k = p[0].Trim().ToLower(), v = p[1].Trim();
                if (k == "ip") localIp = v;
                else if (k == "port") port = int.Parse(v);
                else if (k == "max_logs") maxLogs = int.Parse(v);
            }
        }
        if (args.Length > 0) localIp = args[0];

        udp = new UdpClient(new IPEndPoint(IPAddress.Parse(localIp), port));
        Console.WriteLine("LogServer baslatildi. IP=" + localIp + ", UDP=" + port);

        Thread t = new Thread(Listen);
        t.IsBackground = true;
        t.Start();

        while (running)
        {
            Console.Write("> ");
            string line = Console.ReadLine();
            if (line == null) break;
            line = line.Trim();
            if (line == "") continue;

            if (line == "show ip") Console.WriteLine(localIp);
            else if (line == "echo" || line.StartsWith("echo "))
                Console.WriteLine(line.Length > 4 ? line.Substring(5) : "");
            else if (line == "show logs")
                lock (logs) foreach (string item in logs) Console.WriteLine(item);
            else if (line == "exit" || line == "quit") { running = false; udp.Close(); }
            else Console.WriteLine("Unknown command");
        }
    }

    static void Listen()
    {
        while (running)
        {
            try
            {
                IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                string msg = Encoding.UTF8.GetString(udp.Receive(ref ep)).Trim();
                string entry = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] host=" + ep.Address + " msg=" + msg;
                lock (logs)
                {
                    if (logs.Count >= maxLogs && logs.Count > 0) logs.RemoveAt(0);
                    logs.Add(entry);
                }
                Console.WriteLine(entry);
                Console.Write("> ");
            }
            catch { }
        }
    }
}
