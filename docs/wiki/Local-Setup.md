# Local Setup

## Prerequisites
- Node.js 22 وnpm.
- Docker وDocker Compose للتشغيل المتكامل.
- .NET 10 SDK لتطوير واختبار Backend محليًا.

## Clone
```bash
git clone https://github.com/abdelrhman-elmsawy/AL-FARES-HR-PAYROLL.git
cd AL-FARES-HR-PAYROLL
```

## Environment
أنشئ نسخة محلية من ملف البيئة:

Linux/macOS:
```bash
cp .env.example .env
```

Windows PowerShell:
```powershell
Copy-Item .env.example .env
```

اضبط القيم السرية محليًا:
- `POSTGRES_PASSWORD`: كلمة مرور قوية وفريدة.
- `Jwt__SigningKey`: قيمة عشوائية سرية لا تقل عن 32 بايت.
- `Bootstrap__ManagerUsername`: اسم المدير الأول.
- `Bootstrap__ManagerPassword`: كلمة مرور قوية وفريدة، 12 حرفًا على الأقل وبمزيج من الأحرف والأرقام والرموز.

لا تشارك ملف `.env` ولا ترفعه إلى Git.

## Run with Docker
```bash
docker compose up --build
```

العناوين المحلية:
- Frontend: http://localhost:3000
- API health: http://localhost:8080/health
- Database health: http://localhost:8080/health/database

يُنشأ المدير الأول فقط عندما لا يوجد مستخدمون في قاعدة البيانات. لا توجد بيانات دخول افتراضية.

## Frontend checks
```bash
npm ci
npm run typecheck
npm run build
```

## Backend checks
```bash
dotnet restore backend/AlFares.Tests/AlFares.Tests.csproj
dotnet build backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
dotnet test backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
```

## Database warning
ملف `backend/database/001_initial_schema.sql` هو مخطط التهيئة الأساسي. لا تحذف volume يحتوي بيانات، ولا تعِد تنفيذ المخطط على قاعدة قائمة. استخدم ترحيلًا مضبوطًا ومراجعًا لأي تغيير لاحق.