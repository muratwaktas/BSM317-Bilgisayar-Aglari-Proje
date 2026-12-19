using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class Program
{
    static string localIp = "127.0.0.4";
    static int port = 80;
    static string rootDir = "www";
    static string indexFile = "index.html";
    static bool running = true;
    static TcpListener listener;

    static void Main(string[] args)
    {
        LoadConfig("HTTPServer.conf");

        if (args.Length > 0)
        {
            localIp = args[0];
        }

        string fullRoot = Path.GetFullPath(rootDir);
        listener = new TcpListener(IPAddress.Parse(localIp), port);
        listener.Start();

        Console.WriteLine("HTTP listening on " + localIp + ":" + port + " (Root: " + fullRoot + ")");

        Thread acceptThread = new Thread(AcceptClients);
        acceptThread.IsBackground = true;
        acceptThread.Start();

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
                listener.Stop();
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
            else if (key == "root")
            {
                rootDir = val;
            }
            else if (key == "index")
            {
                indexFile = val;
            }
        }
    }

    static void PrintEvent(string text)
    {
        Console.WriteLine();
        Console.WriteLine(text);
        Console.Write(">");
    }

    static void AcceptClients()
    {
        while (running)
        {
            try
            {
                TcpClient client = listener.AcceptTcpClient();
                Thread clientThread = new Thread(HandleClient);
                clientThread.IsBackground = true;
                clientThread.Start(client);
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

    static void HandleClient(object obj)
    {
        TcpClient client = (TcpClient)obj;
        client.ReceiveTimeout = 15000;
        string remoteText = client.Client.RemoteEndPoint.ToString();

        try
        {
            NetworkStream stream = client.GetStream();
            string requestLine = ReadHttpLine(stream);
            if (requestLine == null)
            {
                return;
            }

            string[] parts = requestLine.Split(' ');
            if (parts.Length != 3)
            {
                SendErrorResponse(stream, "400 Bad Request", true);
                PrintEvent("HTTP BAD REQUEST from " + remoteText + " -> 400");
                FinishStream(client, stream);
                return;
            }

            string method = parts[0];
            string rawPath = parts[1];
            string version = parts[2];

            bool validMethod = (method == "GET" || method == "HEAD");
            bool validVersion = (version == "HTTP/1.0" || version == "HTTP/1.1");
            bool validPath = rawPath.StartsWith("/");

            if (!validMethod || !validVersion || !validPath)
            {
                SendErrorResponse(stream, "400 Bad Request", method != "HEAD");
                PrintEvent("HTTP BAD REQUEST from " + remoteText + " -> 400");
                FinishStream(client, stream);
                return;
            }

            while (true)
            {
                string headerLine = ReadHttpLine(stream);
                if (headerLine == null || headerLine.Length == 0)
                {
                    break;
                }

                if (!headerLine.Contains(":"))
                {
                    SendErrorResponse(stream, "400 Bad Request", method != "HEAD");
                    PrintEvent("HTTP BAD REQUEST from " + remoteText + " -> 400");
                    FinishStream(client, stream);
                    return;
                }
            }

            string relativeFile = rawPath == "/" ? indexFile : rawPath.TrimStart('/');
            relativeFile = relativeFile.Replace('/', Path.DirectorySeparatorChar);

            string targetFile = Path.Combine(Path.GetFullPath(rootDir), relativeFile);
            if (!File.Exists(targetFile))
            {
                SendErrorResponse(stream, "404 Not Found", method == "GET");
                PrintEvent("HTTP " + method + " " + rawPath + " from " + remoteText + " -> 404");
                FinishStream(client, stream);
                return;
            }

            byte[] body = File.ReadAllBytes(targetFile);
            string contentType = GetContentType(targetFile);

            string header = "HTTP/1.1 200 OK\r\n"
                + "Content-Type: " + contentType + "\r\n"
                + "Content-Length: " + body.Length + "\r\n"
                + "Connection: close\r\n\r\n";

            byte[] headerBytes = Encoding.ASCII.GetBytes(header);
            stream.Write(headerBytes, 0, headerBytes.Length);

            if (method == "GET")
            {
                stream.Write(body, 0, body.Length);
            }

            PrintEvent("HTTP " + method + " " + rawPath + " from " + remoteText + " -> 200 (" + body.Length + " bytes)");
            FinishStream(client, stream);
        }
        catch
        {
        }
        finally
        {
            client.Close();
        }
    }

    static void FinishStream(TcpClient client, NetworkStream stream)
    {
        try
        {
            stream.Flush();
            client.Client.Shutdown(SocketShutdown.Send);
            Thread.Sleep(20);
        }
        catch
        {
        }
    }

    static void SendErrorResponse(NetworkStream stream, string statusText, bool sendBody)
    {
        string html = "<html><head><title>" + statusText + "</title></head><body><h1>" + statusText + "</h1></body></html>";
        byte[] body = Encoding.UTF8.GetBytes(html);

        string header = "HTTP/1.1 " + statusText + "\r\n"
            + "Content-Type: text/html; charset=utf-8\r\n"
            + "Content-Length: " + body.Length + "\r\n"
            + "Connection: close\r\n\r\n";

        byte[] headerBytes = Encoding.ASCII.GetBytes(header);
        stream.Write(headerBytes, 0, headerBytes.Length);

        if (sendBody)
        {
            stream.Write(body, 0, body.Length);
        }
    }

    static string ReadHttpLine(NetworkStream stream)
    {
        MemoryStream ms = new MemoryStream();
        bool anyRead = false;

        while (ms.Length < 4096)
        {
            int b = stream.ReadByte();
            if (b == -1)
            {
                if (!anyRead)
                {
                    return null;
                }
                break;
            }

            anyRead = true;
            if (b == 10)
            {
                break;
            }
            if (b != 13)
            {
                ms.WriteByte((byte)b);
            }
        }

        byte[] bytes = ms.ToArray();
        return Encoding.ASCII.GetString(bytes);
    }

    static string GetContentType(string filePath)
    {
        string ext = Path.GetExtension(filePath).ToLower();
        if (ext == ".html" || ext == ".htm")
        {
            return "text/html; charset=utf-8";
        }
        if (ext == ".jpg" || ext == ".jpeg")
        {
            return "image/jpeg";
        }
        return "application/octet-stream";
    }
}
