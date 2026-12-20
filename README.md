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

للتجربة ببيانات وهمية وبدون بطاقة دفع:

- **Frontend:** GitHub Pages على دومين `github.io`.
- **Backend + PostgreSQL:** MonsterASP.NET Free.

الخطة المجانية لدى MonsterASP تعلن عن موقع واحد، 5GB ملفات، 256MB RAM وقاعدة واحدة حتى 1GB، وتدعم .NET 10 وPostgreSQL. يلزم تفعيل HTTPS للـ API يدويًا بطلب دعم في الخطة المجانية. النشر من GitHub في الخطة المجانية يدوي (Pull ثم Build & Publish)، وليس تلقائيًا مع كل Push.

**تحذير مهم:** شروط MonsterASP تنص أن الاستضافة المجانية للتطوير والتجربة والتعلم فقط، وليست للإنتاج أو لمعالجة البيانات الشخصية، ولا تتضمن نسخًا احتياطيًا أو ضمان توافر، ويمكن أرشفة/حذف الموقع والبيانات بعد عدم النشاط أو عدم التحقق. استخدم بيانات تجريبية وهمية فقط؛ لا تضع بيانات موظفين أو مرتبات حقيقية عليها.

### الإعداد الأولي

1. أنشئ موقعًا مجانيًا واحدًا على MonsterASP واختر ASP.NET Core / .NET 10، ثم أنشئ قاعدة PostgreSQL المجانية (حتى 1GB).
2. افتح Git deploy للموقع، اربط المستودع العام `https://github.com/abdelrhman-elmsawy/AL-FARES-HR-PAYROLL.git`، اختر `main`، ثم Deployment type = Build .NET app وحدد `backend/AlFares.Api/AlFares.Api.csproj`.
3. أنشئ PostgreSQL database، افتح WebPGSQL/أداة SQL، ونفّذ `backend/database/001_initial_schema.sql` مرة واحدة.
4. من Environment Variables في لوحة الموقع أضف `ConnectionStrings__DefaultConnection` من تبويب Local access لقاعدة PostgreSQL (صيغة Npgsql)، و`Jwt__SigningKey` (سر عشوائي فريد 32 بايت أو أكثر)، و`Jwt__Issuer=AlFares.HR`، و`Jwt__Audience=AlFares.HR.Client`، وبيانات المدير الأول `Bootstrap__ManagerUsername` و`Bootstrap__ManagerPassword` واسم الشركة `Bootstrap__CompanyName`.
5. اطلب من دعم MonsterASP تفعيل HTTPS المجاني للدومين الفرعي الخاص بالـ API. لا تربط الواجهة به قبل نجاح HTTPS.
6. بعد نشر API وتفعيل HTTPS، انسخ أصل الموقع فقط مثل `https://your-api.runasp.net` (بدون `/api`) وأضفه في GitHub: Settings → Secrets and variables → Actions → Variables باسم `VITE_API_BASE_URL`.
7. في GitHub: Settings → Pages → Build and deployment → Source اختر GitHub Actions. بعدها شغّل workflow `Deploy GitHub Pages` من تبويب Actions. رابط الواجهة سيبقى على GitHub Pages.
8. في Environment Variables على MonsterASP أضف `Frontend__Origin` مساويًا لرابط GitHub Pages كاملًا، مثل `https://abdelrhman-elmsawy.github.io` (أصل الدومين فقط، بدون مسار المستودع)، ثم أعد تشغيل/نشر API.

لا تضع اتصال قاعدة البيانات أو JWT secret أو كلمات المرور في GitHub. أدخلها فقط في لوحة MonsterASP. على الخطة المجانية سيحتاج نشر الـ API إلى Pull وBuild & Publish يدويًا بعد تغييرات الـ backend؛ الواجهة يمكن نشرها من Actions بعد كل تحديث على `main`.