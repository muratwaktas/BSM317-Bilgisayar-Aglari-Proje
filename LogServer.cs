using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class Program
{
    static string benimIp = "127.0.0.5";
    static int port = 5514;
    static int maxLog = 100;
    static bool calisiyor = true;
    static UdpClient sunucu;
    static List<string> loglar = new List<string>();

    static void Main(string[] args)
    {
        // conf varsa ayarlari dosyadan oku
        if (File.Exists("LogServer.conf"))
        {
            string[] satirlar = File.ReadAllLines("LogServer.conf");
            benimIp = satirlar[0].Split('=')[1];
            port = int.Parse(satirlar[1].Split('=')[1]);
            maxLog = int.Parse(satirlar[2].Split('=')[1]);
        }

        // disaridan IP verildiyse onu kullan
        if (args.Length > 0) benimIp = args[0];

        // UDP soketini bu IP ve portta ac
        sunucu = new UdpClient(new IPEndPoint(IPAddress.Parse(benimIp), port));
        Console.WriteLine("LogServer baslatildi. IP=" + benimIp + ", UDP=" + port);

        // konsol donmasin diye gelen loglari ayri thread de dinle
        Thread dinleThread = new Thread(Dinle);
        dinleThread.IsBackground = true;
        dinleThread.Start();

        while (calisiyor)
        {
            Console.Write("> ");
            string komut = Console.ReadLine();
            if (komut == null) break;
            komut = komut.Trim();
            if (komut == "") continue;

            if (komut == "show ip") Console.WriteLine(benimIp);
            else if (komut == "echo" || komut.StartsWith("echo "))
                Console.WriteLine(komut.Length > 4 ? komut.Substring(5) : "");
            else if (komut == "show logs")
                lock (loglar) foreach (string kayit in loglar) Console.WriteLine(kayit);
            else if (komut == "exit" || komut == "quit") { calisiyor = false; sunucu.Close(); }
            else Console.WriteLine("Unknown command");
        }
    }

    // arka planda surekli UDP paketlerini bekler
    static void Dinle()
    {
        while (calisiyor)
        {
            try
            {
                IPEndPoint gonderen = new IPEndPoint(IPAddress.Any, 0);
                string mesaj = Encoding.UTF8.GetString(sunucu.Receive(ref gonderen)).Trim();
                string kayit = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] host=" + gonderen.Address + " msg=" + mesaj;

                // liste doluysa en eski logu silip yenisini ekle
                lock (loglar)
                {
                    if (loglar.Count >= maxLog && loglar.Count > 0) loglar.RemoveAt(0);
                    loglar.Add(kayit);
                }

                Console.WriteLine(kayit);
                Console.Write("> ");
            }
            catch { }
        }
    }
}
