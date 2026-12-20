# Architecture

## نظرة عامة
يتكون النظام من واجهة React منشورة بصورة مستقلة، وASP.NET Core Web API، وقاعدة PostgreSQL.

```text
Browser
  |
  v
React + TypeScript + Vite (GitHub Pages)
  |
  | HTTPS / JSON API + JWT
  v
ASP.NET Core Web API (.NET 10)
  |
  | Entity Framework Core / Npgsql
  v
PostgreSQL
```

## Frontend
المصدر في `frontend/src`. نقطة الدخول `main.tsx`، والتطبيق والتنقل في `App.tsx`. الاتصال بالـ API مركزي في `api.ts`.

الشاشات الموجودة تشمل:
- LoginPage
- EmployeesPage
- AttendancePage
- SchedulesPage وEmployeeSchedulesPage
- BreaksPage
- LeaveManagementPage
- OvertimePage
- FinancePage
- PayrollPage وEmployeePayslipsPage
- ReportsPage

## Backend
مشروع API في `backend/AlFares.Api`:
- `Program.cs`: إعداد وتشغيل التطبيق والخدمات.
- `Endpoints/`: نقاط API.
- `Domain/`: نماذج وقواعد المجال.
- `Data/`: الوصول إلى البيانات وتهيئة EF Core.
- `Services/`: الخدمات المساندة.
- `backend/AlFares.Tests`: اختبارات .NET.

## Database
مخطط التهيئة الأساسي موجود في `backend/database/001_initial_schema.sql`. لا تعِد تطبيقه على قاعدة تحتوي بيانات. تغييرات المخطط المستقبلية يجب أن تتم بترحيلات مراجَعة.

## Authentication
يستخدم النظام ASP.NET Core Identity وJWT. تُرسل الواجهة رمز الوصول مع الطلبات المحمية. تُطبق الصلاحيات في الـ API؛ إخفاء عنصر في الواجهة وحده ليس حاجزًا أمنيًا.

## إعدادات أساسية
تُمرر إعدادات التشغيل الحساسة من متغيرات البيئة، ومنها connection string ومفتاح JWT وبيانات إنشاء المدير الأول. لا تحفظ هذه القيم في Git.