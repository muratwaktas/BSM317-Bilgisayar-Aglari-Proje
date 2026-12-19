# BSM317 Bilgisayar Ağları Projesi

Bartın Üniversitesi Bilgisayar Mühendisliği BSM317 Bilgisayar Ağları dersi (2026-2027 Güz) kapsamında `127.0.0.0/8` yerel ağı üzerinde C# 5 ile hazırlanmış ağ servisleri projesidir.

## Grup Üyeleri ve Modüller

- **İzgi Coşkun** (24010310019) - TELNET (`TELNETServer.cs`, `TELNETServer.conf`)
- **Mustafa Alperen Yüksel** (23010310082) - DHCP (`DHCPServer.cs`, `DHCPServer.conf`, `DynamicHost.cs`)
- **Miraç Alakuş** (24010310005) - DNS (`DNSServer.cs`, `DNSServer.conf`)
- **Enes Demirçekiç** (24010310034) - HTTP (`HTTPServer.cs`, `HTTPServer.conf`, `www/`)
- **Murat Aktaş** (24010310003) - UDP Log (`LoggerHost.cs`, `LoggerHost.conf`, `LogServer.cs`, `LogServer.conf`)

## Dosyalar

- `TELNETServer.cs`, `TELNETServer.conf` (`127.0.0.1:23`, TCP)
- `DHCPServer.cs`, `DHCPServer.conf` (`127.0.0.2:67`, UDP)
- `DynamicHost.cs` (DHCP istemcisi, konfigürasyon dosyası gerekmez)
- `DNSServer.cs`, `DNSServer.conf` (`127.0.0.3:53`, UDP)
- `HTTPServer.cs`, `HTTPServer.conf` (`127.0.0.4:80`, TCP)
- `www/index.html`, `www/logo.jpg` (örnek web sitesi)
- `LoggerHost.cs`, `LoggerHost.conf` (`127.0.0.9`, UDP istemci)
- `LogServer.cs`, `LogServer.conf` (`127.0.0.5:5514`, UDP)
- `Proje_Raporu.pdf` (proje raporu)

## Derleme

Her uygulama tek bir C# kaynak dosyasıdır ve C# 5 ile uyumludur. Windows üzerinde aşağıdaki gibi derlenebilir:

```cmd
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe TELNETServer.cs
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe DHCPServer.cs
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe DynamicHost.cs
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe DNSServer.cs
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe HTTPServer.cs
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe LoggerHost.cs
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe LogServer.cs
```

## Çalıştırma ve Test Özeti

- **TELNET:** `TELNETServer.exe` başlatıp başka bir CMD penceresinden `telnet 127.0.0.1` ile bağlanılır (`show ip`, `echo`, `exit`, `quit`).
- **DHCP:** `DHCPServer.exe` başlatıp bir veya birden fazla `DynamicHost.exe [MAC]` penceresinden `dhcp`, `dhcp renew`, `dhcp release` komutları çalıştırılır. Sunucuda `show leases` ile aktif kiralar görülür.
- **DNS:** `DNSServer.exe` başlatıp `nslookup -q=A www.ex 127.0.0.3` veya `nslookup -q=NS ex 127.0.0.3` ile sorgu gönderilir.
- **HTTP:** `DNSServer.exe` ve `HTTPServer.exe` çalışırken işletim sistemi DNS ayarı `127.0.0.3` yapılıp tarayıcıdan `http://www.ex/` açılır. `404` için `http://www.ex/xxxx`, `400` için `telnet 127.0.0.4 80` ile bozuk istek gönderilir.
- **UDP Log:** Önce `LogServer.exe`, ardından `LoggerHost.exe` başlatılır. `LoggerHost` üzerinden `show ip`, `log <mesaj>`, `exit` çalıştırılır; sunucuda `show logs` ile kayıtlar listelenir.
