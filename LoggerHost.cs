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
        LoadConfig("LoggerHost.conf");

        if (args.Length > 0)
        {
            localIp = args[0];
        }

        Console.WriteLine("LoggerHost starting. IP=" + localIp + ", LogServer=" + serverIp + ":" + serverPort);
        SendLog("LoggerHost (" + localIp + ") starting.");

        bool running = true;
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
                SendLog("source=CONSOLE cmd=show_ip");
                Console.WriteLine("IP: " + localIp);
            }
            else if (line == "echo")
            {
                SendLog("source=CONSOLE cmd=echo");
                Console.WriteLine("");
            }
            else if (line.StartsWith("echo "))
            {
                SendLog("source=CONSOLE cmd=" + line);
                Console.WriteLine(line.Substring(5));
            }
            else if (line.StartsWith("log "))
            {
                string customMsg = line.Substring(4).Trim();
                SendLog("source=CONSOLE event=" + customMsg);
                Console.WriteLine("Log sent.");
            }
            else if (line == "exit" || line == "quit")
            {
                SendLog("source=CONSOLE cmd=" + line);
                SendLog("LoggerHost (" + localIp + ") exiting");
                Console.WriteLine("exiting...");
                running = false;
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
            else if (key == "server_ip")
            {
                serverIp = val;
            }
            else if (key == "server_port")
            {
                int p;
                if (int.TryParse(val, out p))
                {
                    serverPort = p;
                }
            }
        }
    }

    static void SendLog(string text)
    {
        UdpClient client = null;
        try
        {
            IPEndPoint localEP = new IPEndPoint(IPAddress.Parse(localIp), 0);
            client = new UdpClient(localEP);
            byte[] data = Encoding.UTF8.GetBytes(text);
            IPEndPoint targetEP = new IPEndPoint(IPAddress.Parse(serverIp), serverPort);
            client.Send(data, data.Length, targetEP);
        }
        catch
        {
        }
        finally
        {
            if (client != null)
            {
                client.Close();
            }
        }
    }
}
