# Deployment

## Current evaluation architecture
- Frontend: GitHub Pages.
- Backend: موقع MonsterASP الحالي `al-fares-hr-payroll.flyasp.net`.
- Database: PostgreSQL ضمن الاستضافة.

رابط الواجهة:
https://abdelrhman-elmsawy.github.io/AL-FARES-HR-PAYROLL/

رابط API:
https://al-fares-hr-payroll.flyasp.net

## Full instructions
التعليمات التفصيلية ومتغيرات البيئة وخطوات الإعداد موجودة في [دليل النشر المجاني](../FREE-DEPLOYMENT.md). هذا الملف هو المرجع التشغيلي لتلك البيئة؛ راجعه قبل أي تغيير في الاستضافة.

## GitHub Pages
يعتمد بناء الواجهة على متغير `VITE_API_BASE_URL`، وله قيمة افتراضية موضحة في workflow. عند تغيير عنوان API، حدّث إعدادات GitHub Actions Variables وأعد تشغيل Workflow النشر.

## Backend deployment
خطة MonsterASP المجانية تتطلب النشر اليدوي وفق الدليل: Pull latest ثم Build & Publish. لا تفترض أن دفع commit إلى GitHub ينشر Backend تلقائيًا.

## Important limits
الاستضافة المجانية مخصصة للتطوير والتجربة والتقييم حسب شروط المزود، ولا تصلح لتخزين بيانات شخصية أو مالية حقيقية. قد لا تتوفر نسخ احتياطية تلقائية أو ضمان توافر. لا تنشر بيانات حقيقية قبل توفير استضافة مناسبة، HTTPS، نسخ احتياطية مختبرة، ومراجعة أمنية.