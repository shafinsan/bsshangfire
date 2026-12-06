# BSS Automation Suite (`bsshangfire`)

A full-stack enterprise automation platform built with **.NET 10**, **Hangfire**, **SQL Server**, **React 19 + Vite + Tailwind CSS v4**, and an **x86 Windows ZKTeco Biometric Device Agent**.

It automates biometric attendance ingestion & shift reconciliation, daily/monthly fee collection reporting, tuition due SMS/Email alerts with CSV exports, and reliable background job orchestration via Hangfire and an idempotent Notification Outbox.

---

## Architecture Overview

```mermaid
flowchart LR
    ZK["ZKTeco Biometric Devices<br/>(TCP/IP LAN)"] -->|COM SDK x86| Agent["BSS.DeviceAgent.x86<br/>(Windows Service + SQLite Buffer)"]
    Agent -->|HTTPS + X-Agent-Api-Key| Api["BSS.Api<br/>(.NET 10 Web API + Hangfire + SPA)"]
    Browser["Admin Browser"] -->|HTTPS / React SPA| Api
    Api <-->|EF Core / Dapper / Hangfire| Sql["SQL Server<br/>(ERP + auto.* + auto_hf.*)"]
    Api -->|SMTP / SMS Gateway| Notify["Email & SMS Providers"]
```

### Core Components

| Project | Target | Purpose |
| :--- | :--- | :--- |
| `src/BSS.Api` | `net10.0` | ASP.NET Core Web API, Hangfire Server & Dashboard (`/hangfire`), JWT + Agent API Key auth, Rate Limiting, Health Checks (`/health`), and static React SPA host (`wwwroot`). |
| `src/BSS.Business` | `net10.0` | Business logic: Attendance ingestion & shift reconciliation, Daily/Monthly collection reports, Due alerts & CSV export, Outbox processor, Email & SMS gateway strategies. |
| `src/BSS.DataAccess` | `net10.0` | `BssDbContext`, automatic `auto.*` schema & seed initializer (`DbInitializer`), and repositories for Attendance, Collection, Devices, Due, Outbox, and Settings. |
| `src/BSS.Domain` | `net10.0` | Domain entities, enums, DTOs, configuration options, and service/repository interfaces. |
| `src/BSS.DeviceAgent.x86` | `net10.0-windows` (`win-x86`) | Windows Service that polls ZKTeco devices via `Interop.zkemkeeper.dll`, buffers punches locally in SQLite (`buffer/punches.db`), and batches them to `BSS.Api`. |
| `frontend/` | React 19 + Vite + TS | Admin dashboard SPA (Overview, Attendance & Devices, Collections, Due Alerts & CSV, Jobs & Outbox, Settings). Builds directly into `src/BSS.Api/wwwroot`. |
| `tests/` | `net10.0` | `BSS.UnitTests`, `BSS.IntegrationTests`, `BSS.LoadTests`, and `BSS.DeviceAgent.Tests`. |

---

## Project Structure

```text
BSS_HANFIRE/
├── BSS.Automation.sln
├── frontend/                        # React 19 + TypeScript + Tailwind v4 + Vite
│   ├── src/
│   │   ├── components/              # Overview, Attendance, Collection, Due, JobsOutbox, Settings
│   │   ├── api.ts
│   │   ├── App.tsx
│   │   └── types.ts
│   ├── package.json
│   └── vite.config.ts               # Outputs production build to ../src/BSS.Api/wwwroot
├── src/
│   ├── BSS.Api/                     # Web API + Hangfire + SPA host
│   │   ├── Controllers/             # Attendance, Auth, Collection, Dashboard, Devices, Due, Jobs, Settings
│   │   ├── Infrastructure/          # GlobalExceptionHandler, SqlServerHealthCheck
│   │   ├── Security/                # JwtBearer, AgentApiKeyAuthHandler, DashboardAuthorizationHandler
│   │   ├── Services/                # HangfireJobSchedulerSync, PunchIngestionChannelService
│   │   ├── wwwroot/                 # Built frontend assets served by BSS.Api
│   │   ├── appsettings.json
│   │   └── Program.cs
│   ├── BSS.Business/                # Services, SMS strategies, Email, CSV, Outbox, Templates
│   ├── BSS.DataAccess/              # EF Core DbContext, DbInitializer, Repositories
│   ├── BSS.Domain/                  # Entities, Enums, Interfaces, DTOs, Options
│   └── BSS.DeviceAgent.x86/         # ZKTeco x86 Windows Service + local SQLite buffer + SDK DLLs
└── tests/
    ├── BSS.UnitTests/
    ├── BSS.IntegrationTests/
    ├── BSS.LoadTests/
    └── BSS.DeviceAgent.Tests/
```

---

## Prerequisites

- **.NET 10 SDK / ASP.NET Core Runtime 10.0** (for `BSS.Api` and tests)
- **SQL Server** (2019+ / Express / Azure SQL) — `BSS.Api` automatically creates the `auto` schema tables and Hangfire `auto_hf` schema on startup.
- **Node.js 20+** & **npm** (only needed when modifying/rebuilding `frontend/`)
- **Windows (x86 runtime support)** for `BSS.DeviceAgent.x86` if connecting directly to ZKTeco biometric devices via `zkemkeeper.dll`.

---

## Local Development Setup (Step by Step)

### 1. Clone the Repository
```bash
git clone https://github.com/shafinsan/bsshangfire.git
cd bsshangfire
```

### 2. Configure Database & Secrets
Update `src/BSS.Api/appsettings.Development.json` with your SQL Server connection string:
```json
{
  "ConnectionStrings": {
    "BssMvc": "Server=.\\SQLEXPRESS;Database=mvc-test;Trusted_Connection=True;Encrypt=False;TrustServerCertificate=True;MultipleActiveResultSets=True;",
    "Hangfire": "Server=.\\SQLEXPRESS;Database=mvc-test;Trusted_Connection=True;Encrypt=False;TrustServerCertificate=True;MultipleActiveResultSets=True;"
  }
}
```
> On first run, `DbInitializer` automatically creates the `[auto]` schema, tables (`SystemSettings`, `JobScheduleConfigs`, `JobExecutionLogs`, `NotificationOutbox`, `AuditTrails`, etc.), and seeds default job schedules.

### 3. Run the Backend API (`BSS.Api`)
```bash
dotnet restore BSS.Automation.sln
dotnet run --project src/BSS.Api
```
- **API & Built SPA:** `http://localhost:5150`
- **Hangfire Dashboard:** `http://localhost:5150/hangfire`
- **Health Check:** `http://localhost:5150/health`

### 4. (Optional) Run Frontend in Dev Mode with Hot Reload
```bash
cd frontend
npm install
npm run dev
```
- **Vite Dev Server:** `http://localhost:5173` (automatically proxies `/api`, `/hangfire`, and `/health` to `http://localhost:5150`).
- To bundle the frontend into `src/BSS.Api/wwwroot` for production:
```bash
npm run build
```

### 5. Run the ZKTeco Device Agent (`BSS.DeviceAgent.x86` - Windows Only)
1. Register the 32-bit ZKTeco COM SDK (run **as Administrator** once):
   ```bat
   cd src\BSS.DeviceAgent.x86\sdk
   Register_SDK_x86.bat
   ```
2. Verify `src/BSS.DeviceAgent.x86/appsettings.json` (`ApiBaseUrl` and `AgentApiKey` match `BSS.Api`).
3. Run the agent:
   ```bash
   dotnet run --project src/BSS.DeviceAgent.x86
   ```

### 6. Run Tests
```bash
dotnet test BSS.Automation.sln
```

---

## How to Use the Platform

1. **Open the Dashboard:** Navigate to `http://localhost:5150` (or your VPS domain).
2. **Configure Settings (`Settings` tab):**
   - Set **SMS Gateway** credentials/provider and **SMTP Email** settings.
   - Manage **Job Schedules** (`attendance-reconciliation`, `daily-collection`, `monthly-collection`, `due-sms-alert`, `tuition-due-list`, `outbox-processor`) with custom Cron expressions and timezones.
   - Edit **Notification Templates** and **Recipient Emails**.
   - Use **Test Notifications** to verify Email/SMS delivery safely before enabling live alerts.
3. **Register Biometric Devices (`Attendance & Devices` tab):**
   - Add ZKTeco device IPs/ports and sync intervals.
   - Monitor raw punches, employee attendance, and trigger manual **Reconciliation**.
4. **Collections & Due Alerts (`Collections` & `Due Alerts & CSV` tabs):**
   - Preview daily/monthly collections and manually trigger report runs.
   - Preview due lists, export CSV reports, or dispatch due SMS/email alerts.
5. **Monitor Background Jobs (`Jobs & Outbox` tab & `/hangfire`):**
   - View execution logs, trigger any recurring job on demand, inspect the `NotificationOutbox`, and retry failed notifications.
   - Visit `/hangfire` for real-time Hangfire worker queues, retries, and recurring job state.

---

## VPS Deployment Guide (Production)

Because `BSS.Api` is a cross-platform **.NET 10** application with the React SPA bundled into `wwwroot`, you can host it on a **Linux VPS** (recommended for cost, stability, and Nginx/SSL) or a **Windows VPS**.

> **Important Note on ZKTeco Devices:** `BSS.DeviceAgent.x86` uses Windows COM (`zkemkeeper.dll`). If your biometric devices are on a local office LAN and your API is hosted on a cloud VPS, run `BSS.Api` on the **VPS** and run `BSS.DeviceAgent.x86` on a **local Windows PC/Server** on the office LAN pointing `ApiBaseUrl` to `https://your-vps-domain.com`.

---

### Option A: Linux VPS Deployment (Ubuntu 22.04 / 24.04)

#### 1. Install .NET 10 ASP.NET Core Runtime
```bash
sudo apt update && sudo apt upgrade -y
wget https://packages.microsoft.com/config/ubuntu/$(lsb_release -rs)/packages-microsoft-prod.deb -O packages-microsoft-prod.deb
sudo dpkg -i packages-microsoft-prod.deb
rm packages-microsoft-prod.deb
sudo apt update
sudo apt install -y aspnetcore-runtime-10.0 nginx certbot python3-certbot-nginx ufw
```

#### 2. Build & Publish `BSS.Api`
On your build machine (or on the VPS if .NET 10 SDK & Node.js are installed):
```bash
# Build latest frontend into src/BSS.Api/wwwroot
cd frontend && npm ci && npm run build && cd ..

# Publish self-contained or framework-dependent release
dotnet publish src/BSS.Api/BSS.Api.csproj -c Release -o ./publish/bss-api
```
Upload `./publish/bss-api` to `/var/www/bss-api` on your VPS (via `scp`, `rsync`, or CI/CD):
```bash
sudo mkdir -p /var/www/bss-api
sudo chown -R $USER:$USER /var/www/bss-api
# (copy published files into /var/www/bss-api)
```

#### 3. Configure Production Settings (`/var/www/bss-api/appsettings.Production.json`)
Create `appsettings.Production.json` (never commit real production secrets to Git):
```json
{
  "ConnectionStrings": {
    "BssMvc": "Server=YOUR_SQL_SERVER_IP,1433;Database=YOUR_DB;User Id=YOUR_USER;Password=YOUR_STRONG_PASSWORD;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True;",
    "Hangfire": "Server=YOUR_SQL_SERVER_IP,1433;Database=YOUR_DB;User Id=YOUR_USER;Password=YOUR_STRONG_PASSWORD;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True;"
  },
  "Jwt": {
    "Issuer": "BSS.Automation",
    "Audience": "BSS.Dashboard",
    "SigningKey": "REPLACE_WITH_A_64_CHAR_RANDOM_SECRET_KEY",
    "ExpiryMinutes": 480
  },
  "AdminAuth": {
    "Username": "admin",
    "PasswordHash": "REPLACE_WITH_SHA256_PASSWORD_HASH",
    "Role": "Admin",
    "RequireLogin": true
  },
  "DeviceAgent": {
    "AgentApiKey": "REPLACE_WITH_STRONG_AGENT_API_KEY"
  },
  "Cors": {
    "AllowedOrigins": [
      "https://your-domain.com"
    ]
  }
}
```
> **Generate a SHA-256 `PasswordHash`:**
> ```bash
> echo -n "YourStrongAdminPassword" | sha256sum
> ```

#### 4. Create a `systemd` Service (`/etc/systemd/system/bss-api.service`)
```ini
[Unit]
Description=BSS Automation API & Hangfire Server
After=network.target

[Service]
WorkingDirectory=/var/www/bss-api
ExecStart=/usr/bin/dotnet /var/www/bss-api/BSS.Api.dll --urls "http://127.0.0.1:5150"
Restart=always
RestartSec=10
KillSignal=SIGINT
SyslogIdentifier=bss-api
User=www-data
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=DOTNET_PRINT_TELEMETRY_MESSAGE=false

[Install]
WantedBy=multi-user.target
```

Set permissions, enable, and start the service:
```bash
sudo chown -R www-data:www-data /var/www/bss-api
sudo systemctl daemon-reload
sudo systemctl enable bss-api
sudo systemctl start bss-api
sudo systemctl status bss-api
```
View live logs anytime with:
```bash
sudo journalctl -u bss-api -f
```

#### 5. Configure Nginx Reverse Proxy (`/etc/nginx/sites-available/bss-api`)
```nginx
server {
    listen 80;
    server_name your-domain.com;

    client_max_body_size 25M;

    location / {
        proxy_pass         http://127.0.0.1:5150;
        proxy_http_version 1.1;
        proxy_set_header   Upgrade $http_upgrade;
        proxy_set_header   Connection keep-alive;
        proxy_set_header   Host $host;
        proxy_cache_bypass $http_upgrade;
        proxy_set_header   X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header   X-Forwarded-Proto $scheme;
    }
}
```

Enable the site, issue a free SSL certificate, and configure the firewall:
```bash
sudo ln -s /etc/nginx/sites-available/bss-api /etc/nginx/sites-enabled/
sudo nginx -t
sudo systemctl reload nginx

# Enable HTTPS with Let's Encrypt
sudo certbot --nginx -d your-domain.com

# Firewall
sudo ufw allow OpenSSH
sudo ufw allow 'Nginx Full'
sudo ufw enable
```

#### 6. Verify Production Health
- Visit `https://your-domain.com/health` → should return `Healthy`
- Visit `https://your-domain.com` → opens the React Dashboard
- Visit `https://your-domain.com/hangfire` → opens the Hangfire Dashboard (protected when `RequireLogin: true`)

---

### Option B: Windows VPS / On-Premise Windows Server

1. **Publish `BSS.Api` and `BSS.DeviceAgent.x86`:**
   ```powershell
   dotnet publish src\BSS.Api\BSS.Api.csproj -c Release -o C:\Apps\BSS.Api
   dotnet publish src\BSS.DeviceAgent.x86\BSS.DeviceAgent.x86.csproj -c Release -r win-x86 -o C:\Apps\BSS.DeviceAgent
   ```
2. **Register ZKTeco COM SDK (on the machine running `BSS.DeviceAgent.x86`):**
   Run `C:\Apps\BSS.DeviceAgent\sdk\Register_SDK_x86.bat` as **Administrator**.
3. **Install `BSS.DeviceAgent.x86` as a Windows Service:**
   ```powershell
   sc.exe create "BSS.DeviceAgent.x86" binPath= "C:\Apps\BSS.DeviceAgent\BSS.DeviceAgent.x86.exe" start= auto
   sc.exe start "BSS.DeviceAgent.x86"
   ```
4. **Host `BSS.Api`:**
   - Either host behind **IIS** (with the ASP.NET Core 10 Hosting Bundle installed), or run Kestrel as a Windows Service behind Caddy/IIS/Nginx reverse proxy with HTTPS.
5. **Connect `BSS.DeviceAgent.x86` to `BSS.Api`:**
   Update `C:\Apps\BSS.DeviceAgent\appsettings.json`:
   ```json
   {
     "DeviceAgent": {
       "ApiBaseUrl": "https://your-domain.com",
       "AgentApiKey": "REPLACE_WITH_STRONG_AGENT_API_KEY",
       "LocalBufferDbPath": "buffer/punches.db",
       "FlushBatchSize": 500,
       "FlushIntervalSeconds": 5,
       "DevicePollIntervalSeconds": 300
     }
   }
   ```

---

## API Endpoints Summary

| Group | Base Route | Key Endpoints |
| :--- | :--- | :--- |
| **Auth** | `/api/auth` | `POST /login`, `GET /me` |
| **Dashboard** | `/api/dashboard` | `GET /summary` |
| **Attendance** | `/api/attendance` | `POST /ingest-batch`, `POST /ingest-queued`, `GET /raw`, `GET /employees`, `POST /reconcile` |
| **Devices** | `/api/devices` | `GET /`, `GET /agent-config`, `POST /`, `PUT /{deviceId}`, `POST /{deviceId}/mark-synced` |
| **Collections** | `/api/collections` | `GET /preview/daily`, `GET /preview/monthly`, `POST /run/daily`, `POST /run/monthly` |
| **Due & CSV** | `/api/due` | `GET /preview`, `GET /report`, `GET /report/csv`, `POST /alerts/run`, `POST /report/send`, `GET /history` |
| **Jobs & Outbox** | `/api/jobs` | `GET /executions`, `POST /{jobKey}/trigger`, `GET /outbox`, `POST /outbox/{outboxId}/retry`, `POST /outbox/process` |
| **Settings** | `/api/settings` | `GET/PUT /system`, `GET/PATCH /services`, `GET/POST/PUT /emails`, `GET/PUT /schedules`, `GET/PUT /templates`, `GET /audit`, `POST /test-notifications` |
| **Ops** | `/` | `GET /health`, `/hangfire` |

---

## Production Security Checklist

- [ ] Set `AdminAuth:RequireLogin` to `true` and use a strong SHA-256 password hash.
- [ ] Replace `Jwt:SigningKey` with a 64+ character random secret.
- [ ] Replace `DeviceAgent:AgentApiKey` with a strong random API key on both `BSS.Api` and `BSS.DeviceAgent.x86`.
- [ ] Restrict `Cors:AllowedOrigins` to your production domain(s).
- [ ] Always serve `BSS.Api` over **HTTPS** behind Nginx/IIS/Caddy.
- [ ] Keep `appsettings.Production.json` out of Git (use environment variables or server-side config files).
