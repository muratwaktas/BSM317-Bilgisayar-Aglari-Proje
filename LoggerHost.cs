using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

class Program
{
    static string benimIp = "127.0.0.9";
    static string sunucuIp = "127.0.0.5";
    static int sunucuPort = 5514;

    static void Main(string[] args)
    {
        // conf varsa ayarlari dosyadan oku
        if (File.Exists("LoggerHost.conf"))
        {
            string[] satirlar = File.ReadAllLines("LoggerHost.conf");
            benimIp = satirlar[0].Split('=')[1];
            sunucuIp = satirlar[1].Split('=')[1];
            sunucuPort = int.Parse(satirlar[2].Split('=')[1]);
        }

        // disaridan IP verildiyse onu kullan
        if (args.Length > 0) benimIp = args[0];

        Console.WriteLine("LoggerHost starting. IP=" + benimIp + ", LogServer=" + sunucuIp + ":" + sunucuPort);
        LogGonder("LoggerHost (" + benimIp + ") starting.");

        while (true)
        {
            Console.Write("> ");
            string komut = Console.ReadLine();
            if (komut == null) break;
            komut = komut.Trim();
            if (komut == "") continue;

            if (komut == "show ip")
            {
                LogGonder("source=CONSOLE cmd=show_ip");
                Console.WriteLine("IP: " + benimIp);
            }
            else if (komut == "echo" || komut.StartsWith("echo "))
            {
                LogGonder("source=CONSOLE cmd=" + komut);
                Console.WriteLine(komut.Length > 4 ? komut.Substring(5) : "");
            }
            else if (komut.StartsWith("log "))
            {
                LogGonder("source=CONSOLE event=" + komut.Substring(4).Trim());
                Console.WriteLine("Log sent.");
            }
            else if (komut == "exit" || komut == "quit")
            {
                LogGonder("source=CONSOLE cmd=" + komut);
                LogGonder("LoggerHost (" + benimIp + ") exiting");
                Console.WriteLine("exiting...");
                break;
            }
            else Console.WriteLine("Unknown command");
        }
    }

    // mesaji UDP ile sunucuya yollar (cevap beklemez)
    static void LogGonder(string mesaj)
    {
        try
        {
            // kendi IP mize bagliyoruz ki sunucu gondereni dogru gorsun
            using (UdpClient istemci = new UdpClient(new IPEndPoint(IPAddress.Parse(benimIp), 0)))
            {
                byte[] veri = Encoding.UTF8.GetBytes(mesaj);
                istemci.Send(veri, veri.Length, sunucuIp, sunucuPort);
            }
        }
        catch { }
    }
}
