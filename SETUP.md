# Baladi — Installation and setup

Baladi is an Advanced Programming project comprising the Citizen Service Portal and Municipal Case Management application. Both ASP.NET Core applications use separate SQL Server databases and communicate through RabbitMQ.

## 1. Prerequisites

- .NET 8 SDK
- SQL Server (a running local or accessible instance)
- Docker Desktop with Docker Compose for RabbitMQ, or an existing compatible RabbitMQ broker
- Git (optional if using the ZIP)
- Visual Studio 2022 with ASP.NET and web development workload (optional)

Commands below use Windows PowerShell. Run them from the repository root.

## 2. Obtain and build the project

```powershell
git clone --branch master https://github.com/nourashalhoub2-del/Baladi.git
cd Baladi
dotnet restore Baladi.sln
dotnet build Baladi.sln --no-restore
dotnet tool install --global dotnet-ef --version 8.0.22
```

If using the ZIP, extract it and open the folder containing `Baladi.sln` instead of cloning. If dotnet-ef is already installed, check its version and use `dotnet tool update --global dotnet-ef --version 8.0.22` if necessary. NuGet dependencies are declared in the project files.

## 3. Configure local credentials

Replace all angle-bracket placeholders with your own values before running commands. Do not commit credentials. Use the same broker password for both applications.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:RABBITMQ_PASSWORD = '<YOUR_BROKER_PASSWORD>'
dotnet user-secrets set 'RabbitMq:Password' $env:RABBITMQ_PASSWORD --project Baladi.CitizenPortal
dotnet user-secrets set 'RabbitMq:Password' $env:RABBITMQ_PASSWORD --project Baladi.MunicipalityDesk
dotnet user-secrets set 'RabbitMq:UserName' 'baladi' --project Baladi.CitizenPortal
dotnet user-secrets set 'RabbitMq:UserName' 'baladi' --project Baladi.MunicipalityDesk
dotnet user-secrets set 'SeedAdmin:Email' 'admin@baladi.local' --project Baladi.MunicipalityDesk
dotnet user-secrets set 'SeedAdmin:Password' '<YOUR_ADMIN_PASSWORD>' --project Baladi.MunicipalityDesk
```

The admin password must have at least eight characters, an uppercase letter, a lowercase letter and a digit. The default SQL Server configuration uses localhost and Windows authentication. If your SQL Server instance differs, configure both connection strings. Example for Windows authentication:

```powershell
dotnet user-secrets set 'ConnectionStrings:CitizenConnection' 'Server=<SQL_SERVER>;Database=BaladiCitizenDB;Trusted_Connection=True;TrustServerCertificate=True;' --project Baladi.CitizenPortal
dotnet user-secrets set 'ConnectionStrings:MunicipalityConnection' 'Server=<SQL_SERVER>;Database=BaladiMunicipalityDB;Trusted_Connection=True;TrustServerCertificate=True;' --project Baladi.MunicipalityDesk
```

For SQL authentication use `User Id` and `Password` instead of `Trusted_Connection=True`. Use an account with permission to create and migrate the local databases. These certificate settings are for local development only.

## 4. Start RabbitMQ

For a fresh local broker, using the same PowerShell session as above:

```powershell
docker compose up -d
docker exec baladi-rabbitmq rabbitmq-diagnostics -q ping
```

The included Compose file uses RabbitMQ 3 with management UI, ports 5672 and 15672, and persistent storage. For an existing broker, preserve its data and use its actual credentials; do not recreate it or delete volumes. The management UI is at http://localhost:15672. Keep broker ports restricted to trusted local access.

## 5. Create the databases using included migrations

Ensure SQL Server is running. For a fresh installation, run the following from the root. For existing databases, back up and review migrations before applying them.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project Baladi.CitizenPortal --startup-project Baladi.CitizenPortal --context CitizenDbContext
dotnet ef database update --project Baladi.MunicipalityDesk --startup-project Baladi.MunicipalityDesk --context MunicipalityDbContext
```

These commands apply all pending migrations. Migration source files are in each application's `Data/Migrations` directory. No manual schema creation is required if the migrations succeed. Startup does not automatically apply migrations.

## 6. Run the applications

Open two terminals at the repository root:

```powershell
dotnet run --project Baladi.CitizenPortal --launch-profile http
```

```powershell
dotnet run --project Baladi.MunicipalityDesk --launch-profile http
```

- Citizen Portal: http://localhost:5128/Reports — register a citizen account.
- Municipality Desk: http://localhost:5292/Dashboard — sign in with the configured seed administrator credentials.

Optional AI classification can be configured with `AiClassification:ApiKey` in CitizenPortal user secrets. Do not commit API keys.

## 7. Test and verify

```powershell
dotnet test Baladi.Tests/Baladi.Tests.csproj
```

The test project is not listed in the current solution, so target it directly. For a manual smoke test, register a citizen, submit a report, confirm it arrives in Municipality Desk, change its status, and confirm the update appears in Citizen Portal. See `docs/DEMO.md` and `README.md` for additional feature documentation and limitations.

This setup guide was prepared from the submitted source snapshot. A fresh build, live database migration, broker connection and test run must still be verified on a configured machine.
