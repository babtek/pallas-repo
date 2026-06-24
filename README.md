# Pallas

Pallas is a small ASP.NET Core web API that models building energy-efficiency metrics while demonstrating security-aware backend development. It uses SQLite persistence, validated API input, constrained diagnostics, rate limiting, structured logging, automated tests, and Docker-friendly deployment defaults.

The project is intentionally lightweight: it is a portfolio-ready engineering sandbox and learning tool, not a production compliance platform.

## What It Demonstrates

- Minimal API design with ASP.NET Core and Kestrel
- SQLite persistence through Entity Framework Core
- Input validation for user-submitted building metrics
- Dependency injection for calculation and diagnostics services
- Route-level rate limiting for public API surfaces
- Localhost-first network binding with explicit opt-in LAN demo mode
- Container-aware binding for Docker port publishing
- Constrained DNS and TCP diagnostics with host and port allowlists
- Structured JSON logging through Serilog
- Automated unit tests for calculation, validation, and diagnostics policy behavior

## Current Features

### Dashboard

- `GET /` serves a lightweight dashboard for adding and reviewing energy metrics.
- The dashboard calls the API directly, so it works in local runs and Docker containers.

### Energy Metrics API

- `GET /api/metrics` returns stored building energy metrics.
- `POST /api/metrics` validates and stores a new metric.
- Submitted metrics include `buildingName` and `efficiencyScore`.
- The API derives a simple compliance status from the efficiency score:
  - `80-100`: compliant
  - `60-79.99`: conditional
  - below `60`: non-compliant

### Diagnostics API

`GET /api/diagnostics/network` returns a local network-interface snapshot by default.

Optional query modes:

- `?task=dns&target=localhost`
- `?task=scan&target=localhost`

Diagnostics are deliberately constrained. Targets must be plain hostnames or IP addresses, URL-like values are rejected, public and LAN targets are blocked by default, and TCP checks only allow configured ports.

## Security Posture

Pallas is not a network scanner and is not intended to expose unrestricted diagnostics. The security posture is intentionally conservative:

- The API binds to `localhost:5085` by default during local execution.
- Docker execution binds inside the container so published ports can work normally.
- LAN access outside Docker requires `Cors:LanDemoEnabled` to be explicitly enabled.
- CORS is only configured when LAN demo mode has allowed origins.
- Diagnostics can be disabled entirely through configuration.
- Public targets are blocked unless explicitly allowed.
- LAN targets are blocked unless explicitly allowed.
- TCP diagnostics use a configured port allowlist.
- Input validation rejects unsupported building names and invalid scores.
- API errors are kept small while structured logs preserve diagnostic detail.
- Generated database files are ignored by Git.

## Project Layout

```text
pallas-repo/
|-- Dockerfile
|-- Pallas.sln
|-- README.md
|-- docs/
|   `-- windows-firewall.ps1
|-- src/
|   `-- Pallas/
|       |-- Program.cs
|       |-- Model.cs
|       |-- NetworkSecurityService.cs
|       |-- Pallas.csproj
|       |-- appsettings.json
|       |-- appsettings.Development.json
|       `-- Properties/
|           `-- launchSettings.json
`-- tests/
    `-- Pallas.Tests/
        |-- CalculatorTests.cs
        |-- EnergyMetricValidatorTests.cs
        |-- NetworkSecurityServiceTests.cs
        `-- Pallas.Tests.csproj
```

## Tech Stack

- C# / .NET 10
- ASP.NET Core Minimal APIs
- Entity Framework Core
- SQLite
- Serilog
- xUnit
- Docker

## Running Locally

From the repository root:

```powershell
dotnet restore
dotnet run --project src/Pallas/Pallas.csproj
```

The API listens on:

```text
http://localhost:5085
```

Example requests:

```powershell
curl http://localhost:5085/api/metrics
curl http://localhost:5085/api/diagnostics/network
curl "http://localhost:5085/api/diagnostics/network?task=dns&target=localhost"
```

Create a metric:

```powershell
curl -X POST http://localhost:5085/api/metrics `
  -H "Content-Type: application/json" `
  -d "{\"buildingName\":\"North Wing\",\"efficiencyScore\":82.5}"
```

## Running With Docker

From the repository root:

```powershell
docker build -t pallas .
docker run --rm -p 5085:5085 pallas
```

Then open:

```text
http://localhost:5085
```

## LAN Demo Mode And CORS

Pallas binds to `localhost:5085` by default. For a controlled LAN demo, enable LAN mode explicitly and allow only the frontend origins that should call the API.

PowerShell local run:

```powershell
$env:Cors__LanDemoEnabled="true"
$env:Cors__AllowedOrigins__0="http://192.168.1.50:3000"

dotnet run --project src/Pallas/Pallas.csproj
```

Docker run:

```powershell
docker run --rm -p 5085:5085 `
  -e Cors__LanDemoEnabled=true `
  -e Cors__AllowedOrigins__0=http://192.168.1.50:3000 `
  pallas
```

Replace `http://192.168.1.50:3000` with the exact origin of the browser app making requests. CORS allows browser requests from another origin; it does not open the Windows firewall port.

For another device to call the API over the local network, three things must be true:

- Pallas is running with `Cors:LanDemoEnabled=true`.
- Windows firewall allows inbound traffic to port `5085`.
- `Cors:AllowedOrigins` includes the exact origin of the browser client.

If another device opens the dashboard directly at `http://YOUR-PC-LAN-IP:5085`, the dashboard and API share the same origin, so CORS is usually not involved.

## Configuration

Default diagnostics and CORS settings live in `src/Pallas/appsettings.json`:

```json
{
  "Diagnostics": {
    "Enabled": true,
    "AllowLanTargets": false,
    "AllowPublicTargets": false,
    "AllowedHosts": [
      "localhost",
      "127.0.0.1",
      "::1"
    ],
    "AllowedPorts": [
      443
    ]
  },
  "Cors": {
    "LanDemoEnabled": false,
    "AllowedOrigins": []
  }
}
```

For a local portfolio demo, the default settings are recommended. If LAN demo mode is enabled, use a narrow CORS origin allowlist and turn it off when finished.

## Testing

From the repository root:

```powershell
dotnet test
```

The test suite currently covers:

- Compliance status calculation thresholds
- Energy metric validation and trimming
- Rejection of unsafe building names and invalid scores
- Diagnostics target validation
- Default blocking of public and LAN targets
- Port allowlist enforcement

## Windows Firewall Helper

Optional Windows firewall helper functions live in `docs/windows-firewall.ps1`. They are intended for controlled local demos only and are not required for normal localhost or Docker usage.

## Roadmap

- Add endpoint-level integration tests for the Minimal API routes.
- Add GitHub Actions to run `dotnet test` and optionally build the Docker image.
- Consider EF Core migrations if the data model grows beyond the current demo schema.
- Review screenshots or API examples for a final portfolio write-up.

## Status

This project is being prepared as a portfolio piece focused on backend fundamentals, security awareness, and deployment hygiene. Review configuration defaults and generated local database files before publication.
