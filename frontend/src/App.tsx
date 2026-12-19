import { useMemo, useState } from "react";
import {
  Activity, ArrowDownLeft, ArrowUpRight, BadgeDollarSign, Bell, CalendarDays,
  CheckCircle2, ChevronDown, CircleHelp, Clock3, Coffee, FileBarChart,
  LayoutDashboard, Menu, Search, Settings, ShieldCheck, UserRound, Users,
  Wallet, X
} from "lucide-react";

type Section = "overview" | "employees" | "attendance" | "breaks" | "payroll" | "finance" | "reports" | "settings";

const navigation: { id: Section; label: string; icon: typeof LayoutDashboard; group: string }[] = [
  { id: "overview", label: "لوحة التحكم", icon: LayoutDashboard, group: "الرئيسية" },
  { id: "employees", label: "إدارة العاملين", icon: Users, group: "إدارة الموارد البشرية" },
  { id: "attendance", label: "الحضور والانصراف", icon: Clock3, group: "إدارة الموارد البشرية" },
  { id: "breaks", label: "الغداء والاستئذان", icon: Coffee, group: "إدارة الموارد البشرية" },
  { id: "payroll", label: "المرتبات", icon: Wallet, group: "الحسابات" },
  { id: "finance", label: "السُلف والمسحوبات", icon: BadgeDollarSign, group: "الحسابات" },
  { id: "reports", label: "التقارير", icon: FileBarChart, group: "الإدارة" },
  { id: "settings", label: "الإعدادات", icon: Settings, group: "الإدارة" }
];

const sectionTitles: Record<Section, string> = {
  overview: "لوحة التحكم", employees: "إدارة العاملين", attendance: "الحضور والانصراف",
  breaks: "الغداء والاستئذان", payroll: "المرتبات", finance: "السُلف والمسحوبات",
  reports: "التقارير", settings: "إعدادات النظام"
};

function Brand() {
  return (
    <div className="brand">
      <div className="brand-mark" aria-hidden="true">
        <svg viewBox="0 0 56 56" role="img">
          <path d="M8 27 28 9l20 18v20H8Z" fill="none" stroke="currentColor" strokeWidth="3.5" strokeLinejoin="round" />
          <path d="M18 31h20M21 31v10h14V31" fill="none" stroke="currentColor" strokeWidth="2.8" strokeLinecap="round" />
          <path d="M22 24h4m4 0h4" stroke="#C99A2E" strokeWidth="4" strokeLinecap="round" />
          <path d="M16 45c7-3 17-3 24 0" stroke="#C99A2E" strokeWidth="2.5" strokeLinecap="round" />
        </svg>
      </div>
      <div className="brand-copy">
        <strong>الفارس</strong>
        <span>للتجارة واستيراد الأدوات المنزلية</span>
      </div>
    </div>
  );
}

function EmptyState({ title, detail }: { title: string; detail: string }) {
  return (
    <div className="empty-state">
      <div className="empty-icon"><Activity size={25} /></div>
      <strong>{title}</strong>
      <p>{detail}</p>
    </div>
  );
}

function Dashboard() {
  const cards = [
    { title: "إجمالي العاملين", value: "—", note: "لم تتم إضافة عمال بعد", icon: Users, tone: "gold" },
    { title: "الحاضرون الآن", value: "—", note: "بانتظار ربط سجلات الحضور", icon: CheckCircle2, tone: "green" },
    { title: "المتأخرون اليوم", value: "—", note: "يُحسب حسب سياسة كل عامل", icon: Clock3, tone: "blue" },
    { title: "طلبات تحتاج مراجعة", value: "—", note: "لا توجد بيانات تشغيلية بعد", icon: ShieldCheck, tone: "sand" }
  ];
  return (
    <>
      <div className="welcome-row">
        <div>
          <p className="eyebrow">نظرة عامة</p>
          <h2>صباح الخير، أهلاً بك في الفارس</h2>
          <p className="muted">تابع العاملين والحضور والحسابات من مكان واحد.</p>
        </div>
        <div className="date-chip"><CalendarDays size={17} /><span>لوحة متابعة الشركة</span></div>
      </div>
      <div className="stats-grid">
        {cards.map(({ title, value, note, icon: Icon, tone }) => (
          <article className="stat-card" key={title}>
            <div className={`stat-icon ${tone}`}><Icon size={21} /></div>
            <span className="stat-title">{title}</span>
            <strong className="stat-value">{value}</strong>
            <span className="stat-note">{note}</span>
          </article>
        ))}
      </div>
      <div className="dashboard-grid">
        <section className="panel attendance-panel">
          <div className="panel-heading">
            <div><h3>حركة الحضور اليوم</h3><p>ملخص تسجيل الحضور والانصراف</p></div>
            <button className="text-button" type="button">عرض السجل <ArrowUpRight size={15} /></button>
          </div>
          <EmptyState title="لا توجد سجلات حضور حتى الآن" detail="بعد إضافة العاملين وتفعيل تسجيل الحضور، ستظهر الحركة اليومية هنا." />
        </section>
        <section className="panel finance-panel">
          <div className="panel-heading">
            <div><h3>ملخص الحسابات</h3><p>المستحقات والمسحوبات والمدفوعات</p></div>
            <Wallet size={19} className="panel-muted-icon" />
          </div>
          <div className="finance-lines">
            <div><span><ArrowUpRight size={16} /> مستحقات العاملين</span><strong>— ج.م</strong></div>
            <div><span><ArrowDownLeft size={16} /> السُلف والمسحوبات</span><strong>— ج.م</strong></div>
            <div><span><CheckCircle2 size={16} /> المدفوع فعلياً</span><strong>— ج.م</strong></div>
          </div>
          <p className="privacy-note"><ShieldCheck size={15} /> تظهر الأرقام بعد تسجيل البيانات واعتماد الصلاحيات.</p>
        </section>
      </div>
      <section className="panel quick-panel">
        <div className="panel-heading"><div><h3>الوصول السريع</h3><p>الأقسام الأساسية لإدارة العمل اليومي</p></div></div>
        <div className="quick-actions">
          <div><Users /><strong>إضافة عامل</strong><span>إنشاء ملف وظيفي جديد</span></div>
          <div><Clock3 /><strong>تسجيل حضور</strong><span>تسجيل حضور أو انصراف</span></div>
          <div><ArrowDownLeft /><strong>تسجيل مسحوب</strong><span>إضافة حركة مالية موثقة</span></div>
          <div><FileBarChart /><strong>كشف المرتبات</strong><span>مراجعة واعتماد المستحقات</span></div>
        </div>
      </section>
    </>
  );
}

function SectionPlaceholder({ section }: { section: { id: Section; label: string; icon: typeof LayoutDashboard; group: string } }) {
  const descriptions: Record<Section, string> = {
    overview: "", employees: "إدارة الملفات الوظيفية وأنظمة الأجور وجداول العمل.",
    attendance: "تسجيل الحضور والانصراف من العامل أو المسؤول ومراجعة التعديلات.",
    breaks: "متابعة الغداء والاستئذان وفترات الخروج والعودة.",
    payroll: "إعداد كشوف المرتبات ومراجعتها ثم اعتماد المدير قبل الصرف.",
    finance: "دفتر حركات مستقل للسُلف والمسحوبات والخصومات والمكافآت.",
    reports: "تقارير الحضور والمرتبات وكشوف حساب العاملين.",
    settings: "إعداد سياسات الشركة والورديات والصلاحيات وطرق الحساب."
  };
  return (
    <section className="panel section-placeholder">
      <div className="placeholder-symbol"><section.icon size={26} /></div>
      <h2>{sectionTitles[section.id]}</h2>
      <p>{descriptions[section.id]}</p>
      <div className="planned-label"><span /> قسم قيد التنفيذ — لا توجد بيانات تشغيلية</div>
      <EmptyState title="لا توجد بيانات لعرضها" detail="سيظهر المحتوى هنا بعد تنفيذ وربط هذه الوحدة بقاعدة البيانات." />
    </section>
  );
}

export default function App() {
  const [active, setActive] = useState<Section>("overview");
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [query, setQuery] = useState("");
  const current = navigation.find((item) => item.id === active)!;
  const grouped = useMemo(() => {
    const filtered = navigation.filter((item) => item.label.includes(query.trim()));
    return ["الرئيسية", "إدارة الموارد البشرية", "الحسابات", "الإدارة"].map((group) => ({
      group, items: filtered.filter((item) => item.group === group)
    })).filter((group) => group.items.length);
  }, [query]);

  return (
    <div className="app-shell" dir="rtl">
      {sidebarOpen && <button className="mobile-scrim" aria-label="إغلاق القائمة" onClick={() => setSidebarOpen(false)} />}
      <aside className={`sidebar ${sidebarOpen ? "sidebar-open" : ""}`}>
        <div className="sidebar-top">
          <Brand />
          <button className="close-sidebar" onClick={() => setSidebarOpen(false)} aria-label="إغلاق القائمة"><X size={19} /></button>
        </div>
        <div className="workspace-tag"><span className="workspace-dot" /> نظام الإدارة الداخلي</div>
        <div className="nav-search"><Search size={16} /><input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="ابحث في القائمة..." /></div>
        <nav className="side-nav">
          {grouped.map((group) => (
            <div className="nav-group" key={group.group}>
              <span className="nav-caption">{group.group}</span>
              {group.items.map(({ id, label, icon: Icon }) => (
                <button key={id} className={`nav-item ${active === id ? "active" : ""}`} onClick={() => { setActive(id); setSidebarOpen(false); }}>
                  <Icon size={18} strokeWidth={1.9} /><span>{label}</span>{active === id && <span className="active-indicator" />}
                </button>
              ))}
            </div>
          ))}
        </nav>
        <div className="sidebar-bottom">
          <div className="support-card"><CircleHelp size={18} /><div><strong>تحتاج مساعدة؟</strong><span>تواصل مع مسؤول النظام</span></div></div>
          <div className="user-card"><div className="avatar"><UserRound size={18} /></div><div className="user-copy"><strong>مسؤول النظام</strong><span>حساب الإدارة</span></div><ChevronDown size={16} /></div>
        </div>
      </aside>

      <main className="main-area">
        <header className="topbar">
          <div className="topbar-start">
            <button className="mobile-menu" onClick={() => setSidebarOpen(true)} aria-label="فتح القائمة"><Menu size={21} /></button>
            <div className="breadcrumb"><span>الفارس</span><b>/</b><strong>{sectionTitles[active]}</strong></div>
          </div>
          <div className="topbar-actions">
            <span className="system-status"><i /> النظام جاهز للتجهيز</span>
            <button className="icon-button" aria-label="الإشعارات"><Bell size={19} /><i /></button>
            <div className="top-avatar">م</div>
          </div>
        </header>
        <div className="page-content">
          {active === "overview" ? <Dashboard /> : <SectionPlaceholder section={current} />}
          <footer className="footer"><span>© {new Date().getFullYear()} شركة الفارس</span><span>نظام إدارة العاملين والمرتبات <b>•</b> الإصدار التأسيسي</span></footer>
        </div>
      </main>
    </div>
  );
}
