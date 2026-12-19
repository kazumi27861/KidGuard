# Supplementary Router DNS & DoH Hardening (`ROUTER_SETUP.md`)

> ⚠️ **Important Warning:** Router-level DNS/DoH blocking is **only a supplementary layer for your home Wi-Fi**. It **cannot replace KidGuard** when a laptop leaves home, connects to a phone's 4G/5G hotspot, or uses mobile data.

---

## Why Add Router Filtering?

Adding DNS filtering at your router protects **every device on your home Wi-Fi** (smart TVs, tablets, consoles, guest devices) in addition to KidGuard's per-PC enforcement.

### Common Ports & Endpoints to Restrict

- **Port `53` (UDP/TCP):** Optionally redirect outbound DNS queries to your router or a family DNS server (`1.1.1.3` / `1.0.0.3` or `94.140.14.15`).
- **Port `853` (TCP/UDP):** Block outbound **DNS-over-TLS (DoT)** so devices cannot bypass your router's DNS filter.
- **Known DoH bootstrap domains (optional):**
  - `dns.google`, `chrome.cloudflare-dns.com`, `mozilla.cloudflare-dns.com`, `dns.quad9.net`, `dns.adguard-dns.com`.

---

## Quick Setup Guides

### 1. TP-Link (Archer / Deco)
1. Open the router admin panel (usually `http://192.168.0.1` or `http://192.168.1.1`) or the **Tether / Deco** app.
2. Go to **Advanced → Network → DHCP Server** (or **Internet**).
3. Set **Primary DNS** to `1.1.1.3` and **Secondary DNS** to `1.0.0.3` (Cloudflare for Families — malware + adult filter).
4. Under **Advanced → Security → Firewall / Access Control**, block outbound TCP/UDP port **`853`** if supported.
5. Save and reboot the router so devices refresh DHCP leases.

### 2. AsusWRT / AsusWRT-Merlin
1. Open `http://www.asusrouter.com` and sign in.
2. Go to **LAN → DHCP Server** and set **DNS Server 1** = `1.1.1.3`, **DNS Server 2** = `1.0.0.3`.
3. Enable **DNS Director** (if available on your firmware) and set **Global Redirection** = `Router` to catch hardcoded DNS on port `53`.
4. Under **Firewall → Network Services Filter**, add a rule blocking outbound port **`853`**.

### 3. Viettel / MikroTik (ISP Routers)
- **Viettel ONT:** Log into the modem admin page → **Network → LAN → DHCP Server** → set DNS servers to `1.1.1.3` / `1.0.0.3`. *(Some ISP firmware locks DNS fields; in that case, connect your own secondary router behind it.)*
- **MikroTik (RouterOS):**
  - Under **IP → DNS**, set `1.1.1.3,1.0.0.3` and enable `Allow Remote Requests`.
  - Under **IP → Firewall → NAT**, redirect LAN UDP/TCP port `53` traffic to the router (excluding the router's own upstream requests).
  - Under **IP → Firewall → Filter Rules**, drop outbound forward traffic on TCP/UDP port `853`.

---

## Testing Your Home Network
Open a command prompt on any device connected to home Wi-Fi and verify:
```powershell
nslookup example.com
```
If the server responds quickly and known adult/malware test domains are blocked by your chosen family DNS, the supplementary layer is working.
