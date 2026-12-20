# AL FARES HR & Payroll

**شركة الفارس لتجارة واستيراد الأدوات المنزلية**

نظام ويب عربي لإدارة العاملين والحضور والانصراف والمرتبات والسُلف والمسحوبات.

## حالة التنفيذ الحالية

- [x] واجهة React + TypeScript + Vite باللغة العربية وRTL.
- [x] هوية بصرية مستوحاة من ألوان وشعار الفارس.
- [x] ASP.NET Core Web API على .NET 10.
- [x] PostgreSQL schema وEF Core domain model.
- [x] ASP.NET Identity للمستخدمين والأدوار.
- [x] تسجيل دخول JWT مع قفل مؤقت بعد محاولات فاشلة متكررة.
- [x] إنشاء المدير الأول مرة واحدة من متغيرات البيئة.
- [x] API لعرض العاملين وإنشاء عامل جديد، مع عزل بيانات الشركة.
- [x] نموذج واجهة لإضافة العامل ونظام أجره وربطه بالـ API.
- [x] تحقق من سياسات الأجور وحساب إجمالي بنود المرتب واختبارات وحدات.
- [x] GitHub Actions للواجهة والـ Backend والتحقق من PostgreSQL schema.
- [x] أساس Docker Compose لتشغيل PostgreSQL والـ API والواجهة.
- [ ] إدارة الورديات وجداول الدوام الافتراضية والمخصصة.
- [x] API للحضور والانصراف من المسؤول والعامل (عند ربط حساب العامل).
- [x] API للجهاز المشترك باستخدام PIN مع قفل بعد محاولات فاشلة.
- [x] API للغداء والاستئذان مع تحديد المدفوع وغير المدفوع.
- [x] شاشة يومية تعرض جميع العاملين النشطين وحالة تسجيلهم.
- [ ] طلبات الإجازات وموافقاتها.
- [ ] طلبات الإضافي وموافقاتها.
- [ ] دفتر السُلف والمسحوبات والخصومات والمدفوعات.
- [ ] دورة المرتبات الكاملة وموافقة المدير والصرف الجزئي.
- [ ] التقارير، التصدير، واختبارات الأمان والنشر الإنتاجي.

**تنبيه:** النظام في مرحلة التطوير. صفحة العاملين وتسجيل الدخول متصلان بالـ API، لكن لا تستخدمه بعد لحفظ سجلات دوام أو رواتب حقيقية قبل اكتمال الوحدات المالية والتشغيلية ومراجعة الأمان.

## التقنيات

- Frontend: React, TypeScript, Vite.
- Backend: ASP.NET Core Web API (.NET 10).
- Authentication: ASP.NET Core Identity + JWT.
- Database: PostgreSQL + Entity Framework Core.
- Currency: EGP.
- Time zone: Africa/Cairo.
- Language: Arabic RTL.

## التشغيل المحلي باستخدام Docker

1. انسخ `.env.example` إلى ملف محلي باسم `.env`.
2. غيّر `POSTGRES_PASSWORD` إلى كلمة مرور قاعدة قوية وفريدة.
3. غيّر `Jwt__SigningKey` إلى سر عشوائي جديد لا يقل عن 32 بايت.
4. أدخل اسم مستخدم المدير الأول في `Bootstrap__ManagerUsername` وكلمة مرور قوية وفريدة في `Bootstrap__ManagerPassword` (12 حرفًا على الأقل، مع أحرف كبيرة وصغيرة وأرقام ورموز).
5. شغّل:

```bash
docker compose up --build
```

العناوين المحلية:
- واجهة النظام: http://localhost:3000
- API health: http://localhost:8080/health
- Database health: http://localhost:8080/health/database

سجّل الدخول باستخدام بيانات المدير التي وضعتها في ملف `.env`. يتم إنشاء المدير الأول فقط عندما لا يوجد مستخدمون في قاعدة البيانات. لا توجد بيانات دخول افتراضية داخل المستودع.

ملف `backend/database/001_initial_schema.sql` يُنفّذ عند إنشاء PostgreSQL volume لأول مرة. إذا كان لديك volume قديم، فلن يعيد PostgreSQL تنفيذ ملف التهيئة تلقائيًا؛ استخدم ترقية قاعدة بيانات مضبوطة ولا تحذف volume يحتوي بيانات.

## فحوصات المطور

Frontend:

```bash
npm install
npm run typecheck
npm run build
```

Backend:

```bash
dotnet restore backend/AlFares.Tests/AlFares.Tests.csproj
dotnet build backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
dotnet test backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
```

GitHub Actions يتحقق من Restore/Build/Tests، وينفذ سكربت PostgreSQL على خدمة اختبار. يتضمن فحص التكامل تشغيل API، إنشاء المدير الأول، تسجيل الدخول، ثم إنشاء عامل وقراءة بياناته.

## قواعد التشغيل المعتمدة

- لكل عامل سياسة أجر مؤرخة: شهري أو يومي أو بالساعة.
- مواعيد الشركة الأساسية قابلة للتخصيص لكل عامل.
- تسجيل الحضور متاح للعامل أو المسؤول.
- الجهاز المشترك يدعم PIN للعامل وتسجيل المسؤول.
- خصم التأخير حسب سياسة العامل.
- الإضافي وفق سياسة العامل وبعد الموافقات المطلوبة.
- الغداء والاستئذان مصنفان صراحةً كمدفوعين أو غير مدفوعين.
- المدير وحده يعتمد المرتبات.
- لا تُحذف الحركات المالية المعتمدة؛ التصحيح يتم بتسوية أو حركة عكسية موثقة.

## الأمان والخصوصية

- لا ترفع بيانات موظفين حقيقية أو كلمات مرور أو رموز وصول أو قواعد بيانات إنتاجية إلى Git.
- ملف `.env` مستثنى من Git.
- المستودع حاليًا **Public**. حوّله إلى **Private** قبل إضافة أي بيانات شخصية أو مالية حقيقية.
- لا يعتبر المشروع جاهزًا للإنتاج قبل استكمال الصلاحيات التفصيلية، النسخ الاحتياطي، TLS، ومراجعة الأمان.


## النشر المجاني للتجربة

المعمارية المقترحة لتشغيل النظام من رابط عام:

- **Render Static Site (Free):** واجهة React.
- **Render Web Service (Free):** واجهة ASP.NET Core API داخل Docker.
- **Neon Postgres (Free):** قاعدة PostgreSQL.

> حدود الخطط المجانية تتغير. خدمة Render المجانية قد تتوقف بعد 15 دقيقة من عدم النشاط وتحتاج وقتًا للاستيقاظ، بينما قاعدة Render المجانية تنتهي بعد 30 يومًا؛ لذلك لا تستخدم قاعدة Render المجانية لهذا المشروع. Neon Free يوفّر 1GB تخزين و100 CU-hours شهريًا لكل مشروع، مع إيقاف الحوسبة بعد 5 دقائق من عدم النشاط. هذا الترتيب مخصص للتجربة والاستخدام الخفيف وليس بيئة إنتاج مضمونة لبيانات الموظفين والمرتبات.

### إعداد النشر

1. أنشئ مشروع PostgreSQL على Neon بخطة Free، في منطقة أوروبية قريبة.
2. افتح SQL Editor في Neon ونفّذ الملف `backend/database/001_initial_schema.sql` من المستودع على قاعدة البيانات الجديدة.
3. أنشئ Render Web Service من المستودع، الفرع `main`، واختر Docker:
   - Dockerfile Path: `backend/AlFares.Api/Dockerfile`
   - Docker Context: `.`
   - Health Check Path: `/health`
   - Plan: `Free`
4. اضبط متغيرات البيئة التالية في خدمة الـ API:
   - `ConnectionStrings__DefaultConnection`: سلسلة اتصال Neon بصيغة Npgsql مع تفعيل SSL.
   - `Jwt__SigningKey`: سر عشوائي خاص لا يقل عن 32 بايت.
   - `Jwt__Issuer`: `AlFares.HR`
   - `Jwt__Audience`: `AlFares.HR.Client`
   - `Bootstrap__ManagerUsername`: اسم مدير أول جديد.
   - `Bootstrap__ManagerPassword`: كلمة مرور قوية للمدير الأول (12 حرفًا على الأقل، أحرف كبيرة وصغيرة وأرقام ورموز).
   - `Bootstrap__CompanyName`: اسم الشركة.
5. أنشئ Render Static Site من المستودع، الفرع `main`، وحدد:
   - Root Directory: `frontend`
   - Build Command: `npm install && npm run build`
   - Publish Directory: `dist`
   - Environment Variable: `VITE_API_BASE_URL` = رابط خدمة الـ API على Render.
6. بعد إنشاء الواجهة، اضبط `Frontend__Origin` في خدمة الـ API ليطابق رابط Render Static Site بالكامل، ثم أعد نشر الـ API.

لا تضع كلمات المرور أو connection strings أو JWT secrets في ملفات Git أو رسائل عامة. أدخلها مباشرة في لوحة Render في Environment. لا تستخدم بيانات موظفين أو بيانات مرتبات حقيقية على الخطة المجانية قبل مراجعة النسخ الاحتياطي، الخصوصية، وحدود الاستضافة.

### التحديثات التلقائية

فعّل Auto-Deploy من `main` لكلتا خدمتي Render. الواجهة تعيد البناء عند تغييرات مجلد `frontend`، والـ API يعيد البناء عند تغييرات ملفات الـ backend أو Dockerfile. تغييرات قاعدة البيانات تتطلب مراجعة وتطبيق SQL migration مناسبة قبل نشر الكود الذي يعتمد عليها.