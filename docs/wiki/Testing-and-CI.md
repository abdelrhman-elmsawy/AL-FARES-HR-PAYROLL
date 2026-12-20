# Testing and CI

## Local checks

Frontend:
```bash
npm ci
npm run typecheck
npm run build
```

Backend:
```bash
dotnet restore backend/AlFares.Tests/AlFares.Tests.csproj
dotnet build backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
dotnet test backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
```

## GitHub Actions
ملفات workflows موجودة في `.github/workflows`:

- `frontend-ci.yml`: تثبيت الاعتمادات، TypeScript typecheck، وبناء الواجهة.
- `backend-ci.yml`: PostgreSQL test service، التحقق من schema، Restore/Build/Test، واختبارات تكامل API.
- `deploy-pages.yml`: بناء ونشر الواجهة إلى GitHub Pages.
- `monsterasp-playwright.yml`: فحوصات Playwright للواجهة المنشورة وتدفقات UI المحددة، بالإضافة إلى صحة API وقاعدة البيانات.
- `codeql.yml`: تحليل أمني للكود.

## Playwright production smoke checks
السكربت: `.github/scripts/monsterasp-smoke.mjs`.

تتضمن الاختبارات الحالية فحوصات تسجيل الدخول والتنقل باستخدام API mocks للاختبارات الواجهية، مع فحوصات صحة API وقاعدة البيانات الحقيقية. نجاح smoke test لا يثبت كل سيناريوهات النظام ولا يغني عن اختبارات الوحدات والتكامل أو مراجعة يدوية.

## Inspect results
راجع [GitHub Actions](https://github.com/abdelrhman-elmsawy/AL-FARES-HR-PAYROLL/actions) وتأكد أن التشغيل مرتبط بآخر commit على `main`. لا تعتمد على نتيجة Workflow قديم عند تقييم تعديل جديد.