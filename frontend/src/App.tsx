import { useMemo, useState } from "react";
import {
  Activity, ArrowDownLeft, ArrowUpRight, BadgeDollarSign, Bell, CalendarDays,
  CheckCircle2, CircleHelp, Clock3, Coffee, FileBarChart, FileText,
  LayoutDashboard, LogOut, Menu, Search, Settings, ShieldCheck, UserRound,
  Users, Wallet, X
} from "lucide-react";
import EmployeesPage from "./EmployeesPage";
import AttendancePage from "./AttendancePage";
import SchedulesPage from "./SchedulesPage";
import EmployeeSchedulesPage from "./EmployeeSchedulesPage";
import LeaveManagementPage from "./LeaveManagementPage";
import OvertimePage from "./OvertimePage";
import FinancePage from "./FinancePage";
import PayrollPage from "./PayrollPage";
import EmployeePayslipsPage from "./EmployeePayslipsPage";
import ReportsPage from "./ReportsPage";
import LoginPage from "./LoginPage";
import { LoginResponse } from "./api";

type Section = "overview" | "employees" | "employeeSchedules" | "leaves" | "overtime" | "attendance" | "breaks" | "payroll" | "myPayslips" | "finance" | "reports" | "settings";

const navigation: { id: Section; label: string; icon: typeof LayoutDashboard; group: string }[] = [
  { id: "overview", label: "لوحة التحكم", icon: LayoutDashboard, group: "الرئيسية" },
  { id: "employees", label: "إدارة العاملين", icon: Users, group: "إدارة الموارد البشرية" },
  { id: "employeeSchedules", label: "جداول العاملين", icon: CalendarDays, group: "إدارة الموارد البشرية" },
  { id: "leaves", label: "الإجازات", icon: CalendarDays, group: "إدارة الموارد البشرية" },
  { id: "overtime", label: "العمل الإضافي", icon: Clock3, group: "إدارة الموارد البشرية" },
  { id: "attendance", label: "الحضور والانصراف", icon: Clock3, group: "إدارة الموارد البشرية" },
  { id: "breaks", label: "الغداء والاستئذان", icon: Coffee, group: "إدارة الموارد البشرية" },
  { id: "payroll", label: "المرتبات", icon: Wallet, group: "الحسابات" },
  { id: "myPayslips", label: "قسائم راتبي", icon: FileText, group: "حساباتي" },
  { id: "finance", label: "السُلف والمسحوبات", icon: BadgeDollarSign, group: "الحسابات" },
  { id: "reports", label: "التقارير", icon: FileBarChart, group: "الإدارة" },
  { id: "settings", label: "الإعدادات", icon: Settings, group: "الإدارة" }
];

const sectionTitles: Record<Section, string> = {
  overview: "لوحة التحكم", employees: "إدارة العاملين", employeeSchedules: "جداول العاملين", leaves: "إدارة الإجازات", overtime: "العمل الإضافي", attendance: "الحضور والانصراف",
  breaks: "الغداء والاستئذان", payroll: "المرتبات", myPayslips: "قسائم راتبي", finance: "السُلف والمسحوبات",
  reports: "التقارير", settings: "إعدادات النظام"
};

function Brand() {
  return (
    <div className="brand">
      <div className="brand-mark"><img src="/brand/logo.svg" alt="شعار شركة الفارس" /></div>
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

function Dashboard({ employeeCount }: { employeeCount?: number }) {
  const cards = [
    { title: "إجمالي العاملين", value: employeeCount === undefined ? "—" : String(employeeCount), note: employeeCount === undefined ? "سيتم تحميل المؤشر مع بيانات لوحة التحكم" : "عامل مسجل في قاعدة البيانات", icon: Users, tone: "gold" },
    { title: "الحاضرون الآن", value: "—", note: "لم يتم ربط سجلات الحضور بعد", icon: CheckCircle2, tone: "green" },
    { title: "المتأخرون اليوم", value: "—", note: "يُحسب حسب سياسة كل عامل", icon: Clock3, tone: "blue" },
    { title: "طلبات تحتاج مراجعة", value: "—", note: "في انتظار تنفيذ سير الموافقات", icon: ShieldCheck, tone: "sand" }
  ];
  return (
    <>
      <div className="welcome-row">
        <div>
          <p className="eyebrow">نظرة عامة</p>
          <h2>أهلاً بك في نظام الفارس</h2>
          <p className="muted">إدارة العاملين والحضور والحسابات من مكان واحد.</p>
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
          </div>
          <EmptyState title="وحدة الحضور قيد التنفيذ" detail="سيتم عرض حركات الحضور والانصراف الحقيقية بعد استكمال API الحضور والورديات." />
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
          <p className="privacy-note"><ShieldCheck size={15} /> لا تظهر أرقام مالية قبل ربط دفتر الحسابات.</p>
        </section>
      </div>
      <section className="panel quick-panel">
        <div className="panel-heading"><div><h3>الوصول السريع</h3><p>الأقسام الأساسية لإدارة العمل اليومي</p></div></div>
        <div className="quick-actions">
          <div><Users /><strong>إدارة العاملين</strong><span>ملفات العاملين وأنظمة الأجور</span></div>
          <div><Clock3 /><strong>تسجيل حضور</strong><span>قيد التنفيذ</span></div>
          <div><ArrowDownLeft /><strong>تسجيل مسحوب</strong><span>قيد التنفيذ</span></div>
          <div><FileBarChart /><strong>كشف المرتبات</strong><span>قيد التنفيذ</span></div>
        </div>
      </section>
    </>
  );
}

function SectionPlaceholder({ section }: { section: Section }) {
  const descriptions: Record<Section, string> = {
    overview: "", employees: "", employeeSchedules: "", leaves: "", overtime: "",
    myPayslips: "عرض قسائم الراتب الخاصة بحساب العامل.",
    attendance: "تسجيل الحضور والانصراف من العامل أو المسؤول ومراجعة التعديلات.",
    breaks: "متابعة الغداء والاستئذان وفترات الخروج والعودة.",
    payroll: "إعداد كشوف المرتبات ومراجعتها ثم اعتماد المدير قبل الصرف.",
    finance: "دفتر حركات مستقل للسُلف والمسحوبات والخصومات والمكافآت.",
    reports: "تقارير الحضور والمرتبات وكشوف حساب العاملين.",
    settings: "إعداد سياسات الشركة والورديات والصلاحيات وطرق الحساب."
  };
  const Icon = navigation.find(item => item.id === section)?.icon ?? LayoutDashboard;
  return (
    <section className="panel section-placeholder">
      <div className="placeholder-symbol"><Icon size={26} /></div>
      <h2>{sectionTitles[section]}</h2>
      <p>{descriptions[section]}</p>
      <div className="planned-label"><span /> الوحدة قيد التنفيذ</div>
      <EmptyState title="لم يتم تفعيل هذه الوحدة بعد" detail="لن تظهر بيانات تجريبية؛ ستظهر البيانات الفعلية بعد ربط الوحدة بقاعدة البيانات واختبارها." />
    </section>
  );
}

export default function App() {
  const [session, setSession] = useState<LoginResponse | null>(null);
  const [active, setActive] = useState<Section>("overview");
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [query, setQuery] = useState("");
  const canViewStaffOperations = session?.user.roles.some(role => ["Manager", "Accountant", "Supervisor"].includes(role)) ?? false;
  const canViewFinance = session?.user.roles.some(role => ["Manager", "Accountant"].includes(role)) ?? false;
  const canViewPayroll = session?.user.roles.some(role => ["Manager", "Accountant"].includes(role)) ?? false;
  const canViewMyPayslips = session?.user.roles.includes("Employee") ?? false;
  const canAccessInternalApp = canViewStaffOperations || canViewFinance;
  const visibleNavigation = navigation.filter(item => {
    if (!canAccessInternalApp
      && !["overview", "myPayslips"].includes(item.id)
      && !(canViewMyPayslips && ["leaves", "overtime"].includes(item.id))) return false;
    if (item.id === "myPayslips") return canViewMyPayslips;
    if (item.id === "employees") return canViewStaffOperations;
    if (item.id === "finance") return canViewFinance;
    if (item.id === "payroll") return canViewPayroll;
    if (item.id === "reports") return canViewFinance;
    if (item.id === "leaves" || item.id === "overtime")
      return canViewStaffOperations || canViewMyPayslips;
    if (item.id === "employeeSchedules") return canViewStaffOperations;
    return true;
  });
  const current = visibleNavigation.find((item) => item.id === active) ?? navigation[0];
  const grouped = useMemo(() => {
    const filtered = visibleNavigation.filter((item) => item.label.includes(query.trim()));
    return ["الرئيسية", "إدارة الموارد البشرية", "الحسابات", "حساباتي", "الإدارة"].map((group) => ({
      group, items: filtered.filter((item) => item.group === group)
    })).filter((group) => group.items.length);
  }, [query, canViewStaffOperations, canViewFinance, canViewPayroll, canViewMyPayslips]);

  if (!session) {
    return <LoginPage onLogin={(value) => { setSession(value); setActive("overview"); }} />;
  }

  const canManageEmployees = session.user.roles.includes("Manager");
  const displayRole = session.user.roles.includes("Manager") ? "مدير النظام"
    : session.user.roles.includes("Accountant") ? "محاسب"
    : session.user.roles.includes("Supervisor") ? "مشرف" : "موظف";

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
          <div className="user-card">
            <div className="avatar"><UserRound size={18} /></div>
            <div className="user-copy"><strong>{session.user.username}</strong><span>{displayRole}</span></div>
            <button className="logout-button" onClick={() => setSession(null)} aria-label="تسجيل الخروج" title="تسجيل الخروج"><LogOut size={16} /></button>
          </div>
        </div>
      </aside>

      <main className="main-area">
        <header className="topbar">
          <div className="topbar-start">
            <button className="mobile-menu" onClick={() => setSidebarOpen(true)} aria-label="فتح القائمة"><Menu size={21} /></button>
            <div className="breadcrumb"><span>الفارس</span><b>/</b><strong>{sectionTitles[active]}</strong></div>
          </div>
          <div className="topbar-actions">
            <span className="system-status"><i /> تم تسجيل الدخول</span>
            <button className="icon-button" aria-label="الإشعارات"><Bell size={19} /></button>
            <div className="top-avatar">{session.user.username.slice(0, 1).toLocaleUpperCase("ar")}</div>
          </div>
        </header>
        <div className="page-content">
          {active === "overview" && <Dashboard />}
          {active === "employees" && <EmployeesPage token={session.accessToken} canManage={canManageEmployees} />}
          {active === "employeeSchedules" && <EmployeeSchedulesPage token={session.accessToken} canManage={canManageEmployees} />}
          {active === "leaves" && <LeaveManagementPage
            token={session.accessToken}
            canCreate={canManageEmployees || session.user.roles.includes("Supervisor") || session.user.roles.includes("Employee")}
            canReview={canManageEmployees}
            ownEmployeeId={session.user.roles.includes("Employee") ? session.user.employeeId : null}
          />}
          {active === "overtime" && <OvertimePage
            token={session.accessToken}
            canCreate={canManageEmployees || session.user.roles.includes("Supervisor") || session.user.roles.includes("Employee")}
            canReview={canManageEmployees}
            employeeMode={session.user.roles.includes("Employee")}
          />}
          {active === "myPayslips" && <EmployeePayslipsPage token={session.accessToken} />}
          {active === "payroll" && <PayrollPage
            token={session.accessToken}
            canCreatePeriod={canManageEmployees}
            canCalculate={canViewPayroll}
            canApprove={canManageEmployees}
            canRecordPayments={canViewPayroll}
          />}
          {active === "finance" && <FinancePage token={session.accessToken} canCreate={canManageEmployees || session.user.roles.includes("Accountant")} canReview={canManageEmployees} />}
          {active === "reports" && <ReportsPage token={session.accessToken} />}
          {active === "attendance" && <AttendancePage
            token={session.accessToken}
            canRecord={session.user.roles.includes("Manager") || session.user.roles.includes("Supervisor")}
          />}
          {active === "settings" && <SchedulesPage
            token={session.accessToken}
            canManage={session.user.roles.includes("Manager")}
          />}
          {!["overview", "employees", "employeeSchedules", "leaves", "overtime", "payroll", "myPayslips", "finance", "reports", "attendance", "settings"].includes(active) && <SectionPlaceholder section={current.id} />}
          <footer className="footer"><span>© {new Date().getFullYear()} شركة الفارس</span><span>نظام إدارة العاملين والمرتبات <b>•</b> الإصدار التأسيسي</span></footer>
        </div>
      </main>
    </div>
  );
}
