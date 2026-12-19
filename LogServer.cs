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
    static UdpClient udpServer;
    static List<string> logs = new List<string>();
    static object logLock = new object();

    static void Main(string[] args)
    {
        LoadConfig("LogServer.conf");

        if (args.Length > 0)
        {
            localIp = args[0];
        }

        udpServer = new UdpClient(new IPEndPoint(IPAddress.Parse(localIp), port));

        Console.WriteLine("LogServer baslatildi. IP=" + localIp + ", UDP=" + port);

        Thread listenThread = new Thread(ListenLoop);
        listenThread.IsBackground = true;
        listenThread.Start();

        while (running)
        {
            Console.Write("> ");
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
            else if (line == "show logs")
            {
                ShowLogs();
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
            else if (key == "port")
            {
                int p;
                if (int.TryParse(val, out p))
                {
                    port = p;
                }
            }
            else if (key == "max_logs")
            {
                int m;
                if (int.TryParse(val, out m) && m > 0)
                {
                    maxLogs = m;
                }
            }
        }
    }

    static void ShowLogs()
    {
        lock (logLock)
        {
            if (logs.Count == 0)
            {
                Console.WriteLine("No logs stored.");
                return;
            }

            for (int i = 0; i < logs.Count; i++)
            {
                Console.WriteLine(logs[i]);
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
                string message = Encoding.UTF8.GetString(data).Trim();
                string timeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                string entry = "[" + timeText + "] host=" + remoteEP.Address.ToString() + " msg=" + message;

                lock (logLock)
                {
                    while (logs.Count >= maxLogs)
                    {
                        logs.RemoveAt(0);
                    }
                    logs.Add(entry);
                }

                Console.WriteLine(entry);
                Console.Write("> ");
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
}
