# CareFlow HMS — Developer Quick Reference Guide

The project is cleanly separated into top-level **`frontend/`** and **`backend/`** directories for clear isolation and simple management.

```
HospitalManagementSystem/
├── backend/                              # All .NET Clean Architecture Projects
│   ├── HospitalManagement.Api/           # Web API Controllers, Cors, Serilog, Swagger
│   ├── HospitalManagement.Application/   # Use Cases, DTOs, Validators, Services
│   ├── HospitalManagement.Domain/        # Domain Entities & Business Rules
│   ├── HospitalManagement.Infrastructure/ # EF Core DbContext, Migrations, Repositories
│   ├── HospitalManagement.Tests/         # xUnit Test Suite
│   └── HospitalManagement.slnx           # .NET Solution File
│
└── frontend/                             # Angular 21 Standalone + TypeScript Application
    ├── src/                              # Clean Architecture Angular application
    ├── package.json
    ├── angular.json
    └── tsconfig.json
```

---

## 🎨 FRONTEND GUIDE (Angular 21 + TypeScript)

### Location
Path: `d:\Projects\HospitalManagementSystem\frontend`

### 1. Environment Setup (Run once per terminal session)
```powershell
$env:Path = "C:\Program Files\nodejs;$env:Path"
```

### 2. Development Server
```powershell
cd d:\Projects\HospitalManagementSystem\frontend
npm run dev
```
*Access UI at: `https://localhost:5173`*

### 3. Production Build
```powershell
cd d:\Projects\HospitalManagementSystem\frontend
npm run build
```

### 4. Code Formatting (Prettier)
```powershell
cd d:\Projects\HospitalManagementSystem\frontend
npm run format
```

---

## ⚙️ BACKEND GUIDE (ASP.NET Core 10 + PostgreSQL / SQL Server)

### Location
Path: `d:\Projects\HospitalManagementSystem\backend`

### 1. Run Web API Server
```powershell
cd d:\Projects\HospitalManagementSystem\backend
dotnet run --project HospitalManagement.Api\HospitalManagement.Api.csproj
```
*Access API at: `https://localhost:7000`*
*Access Swagger UI at: `https://localhost:7000/swagger`*

### 2. Build Solution
```powershell
cd d:\Projects\HospitalManagementSystem\backend
dotnet build HospitalManagement.slnx
```

### 3. Run Unit Tests
```powershell
cd d:\Projects\HospitalManagementSystem\backend
dotnet test HospitalManagement.slnx
```

### 4. Code Formatting (`dotnet format`)
```powershell
cd d:\Projects\HospitalManagementSystem\backend
dotnet format HospitalManagement.slnx
```

### 5. EF Core Database Migrations (Database `HMS`)
```powershell
cd d:\Projects\HospitalManagementSystem\backend

# Install or update the EF Core CLI (matches the EF Core package version)
dotnet tool install --global dotnet-ef --version 10.0.15

# PostgreSQL migrations
$env:DatabaseProvider = "PostgreSql"
$env:ConnectionStrings__PostgreSqlConnection = "Host=localhost;Port=5432;Database=HMS;Username=postgres;Password=<your-password>"
dotnet ef migrations add <MigrationName> --project HospitalManagement.PostgreSqlMigrations --startup-project HospitalManagement.Api --output-dir Migrations
dotnet ef database update --project HospitalManagement.PostgreSqlMigrations --startup-project HospitalManagement.Api

# SQL Server migrations (set the provider and connection for this terminal)
$env:DatabaseProvider = "SqlServer"
$env:ConnectionStrings__SqlServerConnection = "<SQL Server connection string>"
dotnet ef migrations add <MigrationName> --project HospitalManagement.Infrastructure --startup-project HospitalManagement.Api
dotnet ef database update --project HospitalManagement.Infrastructure --startup-project HospitalManagement.Api
```

At runtime, `DatabaseProvider=Auto` probes PostgreSQL first and falls back to SQL Server if a SQL Server connection is configured and reachable. Set `DatabaseProvider` to `PostgreSql`, `SqlServer`, or `SMSS` to force a provider. LocalDB is Windows-only; use a normal SQL Server connection string on Linux. Existing development data is preserved unless `Database:ResetDevelopmentData=true` is explicitly set.
