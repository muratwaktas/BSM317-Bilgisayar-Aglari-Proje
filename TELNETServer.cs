using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class Program
{
    static string localIp = "127.0.0.1";
    static int port = 23;
    static bool running = true;
    static TcpListener listener;

    static void Main(string[] args)
    {
        LoadConfig("TELNETServer.conf");

        if (args.Length > 0)
        {
            localIp = args[0];
        }

        listener = new TcpListener(IPAddress.Parse(localIp), port);
        listener.Start();

        Console.WriteLine("TELNET listening on " + localIp + ":" + port);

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
        string remoteText = client.Client.RemoteEndPoint.ToString();
        PrintEvent("Accepted " + remoteText + " on " + localIp + ":" + port);

        try
        {
            NetworkStream stream = client.GetStream();
            bool echoEnabled = false;
            bool willEchoSent = true;

            byte[] initWillEcho = new byte[] { 255, 251, 1 };
            stream.Write(initWillEcho, 0, initWillEcho.Length);

            SendText(stream, ">");

            StringBuilder buffer = new StringBuilder();
            bool lastWasCr = false;

            while (running && client.Connected)
            {
                int b = stream.ReadByte();
                if (b == -1)
                {
                    break;
                }

                if (b == 255)
                {
                    int cmd = stream.ReadByte();
                    if (cmd == -1)
                    {
                        break;
                    }

                    if (cmd == 251 || cmd == 252 || cmd == 253 || cmd == 254)
                    {
                        int opt = stream.ReadByte();
                        if (opt == -1)
                        {
                            break;
                        }

                        if (cmd == 253 && opt == 1)
                        {
                            echoEnabled = true;
                            if (!willEchoSent)
                            {
                                byte[] reply = new byte[] { 255, 251, 1 };
                                stream.Write(reply, 0, reply.Length);
                                willEchoSent = true;
                            }
                        }
                        else if (cmd == 254 && opt == 1)
                        {
                            echoEnabled = false;
                            if (willEchoSent)
                            {
                                byte[] reply = new byte[] { 255, 252, 1 };
                                stream.Write(reply, 0, reply.Length);
                                willEchoSent = false;
                            }
                        }
                        else if (cmd == 253)
                        {
                            byte[] reply = new byte[] { 255, 252, (byte)opt };
                            stream.Write(reply, 0, reply.Length);
                        }
                        else if (cmd == 251)
                        {
                            byte[] reply = new byte[] { 255, 254, (byte)opt };
                            stream.Write(reply, 0, reply.Length);
                        }
                    }

                    continue;
                }

                if (lastWasCr)
                {
                    lastWasCr = false;
                    if (b == 10 || b == 0)
                    {
                        continue;
                    }
                }

                if (b == 8 || b == 127)
                {
                    if (buffer.Length > 0)
                    {
                        buffer.Remove(buffer.Length - 1, 1);
                        if (echoEnabled)
                        {
                            byte[] bs = new byte[] { 8, 32, 8 };
                            stream.Write(bs, 0, bs.Length);
                        }
                    }
                    continue;
                }

                if (b == 13 || b == 10)
                {
                    if (b == 13)
                    {
                        lastWasCr = true;
                    }

                    if (echoEnabled)
                    {
                        SendText(stream, "\r\n");
                    }

                    string command = buffer.ToString().Trim();
                    buffer.Clear();

                    if (command.Length > 0)
                    {
                        PrintEvent("[" + localIp + "] TELNET (" + remoteText + "): " + command);
                    }

                    bool shouldClose = ProcessClientCommand(stream, command);
                    if (shouldClose)
                    {
                        stream.Flush();
                        client.Client.Shutdown(SocketShutdown.Send);
                        Thread.Sleep(50);
                        break;
                    }

                    SendText(stream, ">");
                    continue;
                }

                if (b >= 32)
                {
                    buffer.Append((char)b);
                    if (echoEnabled)
                    {
                        stream.WriteByte((byte)b);
                    }
                }
            }
        }
        catch
        {
        }
        finally
        {
            client.Close();
        }
    }

    static bool ProcessClientCommand(NetworkStream stream, string command)
    {
        if (command.Length == 0)
        {
            return false;
        }

        if (command == "show ip")
        {
            SendText(stream, localIp + "\r\n");
            return false;
        }

        if (command == "echo")
        {
            SendText(stream, "\r\n");
            return false;
        }

        if (command.StartsWith("echo "))
        {
            SendText(stream, command.Substring(5) + "\r\n");
            return false;
        }

        if (command == "exit" || command == "quit")
        {
            SendText(stream, "Bye\r\n");
            return true;
        }

        SendText(stream, "Unknown command\r\n");
        return false;
    }

    static void SendText(NetworkStream stream, string text)
    {
        byte[] data = Encoding.ASCII.GetBytes(text);
        stream.Write(data, 0, data.Length);
    }
}
