import { useEffect, useMemo, useState } from "react";
import type { FormEvent } from "react";
import {
  Activity, ArrowUpRight, BadgeDollarSign, Bell, CalendarDays,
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
import { apiRequest, Employee, LoginResponse } from "./api";
import { DailyAttendanceItem, DailyAttendanceResponse } from "./attendanceTypes";
import BreaksPage from "./BreaksPage";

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
      <div className="brand-mark"><img src={`${import.meta.env.BASE_URL}brand/logo-mark.svg`} alt="شعار شركة الفارس" /></div>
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

function cairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo", year: "numeric", month: "2-digit", day: "2-digit"
  }).formatToParts(new Date());
  const values = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return values.year + "-" + values.month + "-" + values.day;
}
function formatDashboardTime(value: string | null) {
  return value ? new Intl.DateTimeFormat("ar-EG", {
    timeZone: "Africa/Cairo", hour: "2-digit", minute: "2-digit"
  }).format(new Date(value)) : "—";
}
function attendanceLabel(status: DailyAttendanceItem["status"]) {
  if (status === null) return "لم يسجل";
  const labels: Record<Exclude<DailyAttendanceItem["status"], null>, string> = {
    present: "حاضر", late: "متأخر", absent: "غائب", leave: "إجازة",
    holiday: "عطلة", restDay: "راحة", incomplete: "غير مكتمل"
  };
  return labels[status];
}
function Dashboard({ token, employeeMode, canViewFinance, canViewStaff, onNavigate }: {
  token: string; employeeMode: boolean; canViewFinance: boolean; canViewStaff: boolean;
  onNavigate: (section: Section) => void;
}) {
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [sessions, setSessions] = useState<DailyAttendanceItem[]>([]);
  const [mySession, setMySession] = useState<DailyAttendanceItem | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const today = useMemo(cairoDate, []);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    async function load() {
      try {
        if (employeeMode) {
          const own = await apiRequest<DailyAttendanceItem | undefined>("/api/attendance/me", token);
          if (active) setMySession(own ?? null);
        } else {
          const [staff, daily] = await Promise.all([
            apiRequest<Employee[]>("/api/employees", token),
            apiRequest<DailyAttendanceResponse>("/api/attendance/daily?workDate=" + encodeURIComponent(today), token)
          ]);
          if (active) { setEmployees(staff); setSessions(daily.sessions); }
        }
      } catch (err) {
        if (active) setError(err instanceof Error ? err.message : "تعذر تحميل بيانات لوحة التحكم.");
      } finally {
        if (active) setLoading(false);
      }
    }
    void load();
    return () => { active = false; };
  }, [token, employeeMode, today]);

  const activeEmployees = employees.filter(item => item.status === "active").length;
  const present = employeeMode ? (mySession?.checkInUtc ? 1 : 0) : sessions.filter(item => item.checkInUtc !== null).length;
  const late = employeeMode ? (mySession?.status === "late" ? 1 : 0) : sessions.filter(item => item.status === "late").length;
  const working = employeeMode ? (mySession?.checkInUtc && !mySession.checkOutUtc ? 1 : 0)
    : sessions.filter(item => item.checkInUtc !== null && item.checkOutUtc === null).length;
  const cards = employeeMode ? [
    { title: "حالة حضورك اليوم", value: loading ? "—" : mySession ? attendanceLabel(mySession.status) : "لم تسجل", note: today, icon: CheckCircle2, tone: "green" },
    { title: "وقت الحضور", value: loading ? "—" : formatDashboardTime(mySession?.checkInUtc ?? null), note: "بتوقيت القاهرة", icon: Clock3, tone: "blue" },
    { title: "وقت الانصراف", value: loading ? "—" : formatDashboardTime(mySession?.checkOutUtc ?? null), note: "بتوقيت القاهرة", icon: LogOut, tone: "gold" },
    { title: "خروج مفتوح", value: loading ? "—" : String(mySession?.openBreakCount ?? 0), note: "الغداء والاستئذان", icon: Coffee, tone: "sand" }
  ] : [
    { title: "العاملون النشطون", value: loading ? "—" : String(activeEmployees), note: "من ملفات العاملين", icon: Users, tone: "gold" },
    { title: "سجلوا الحضور", value: loading ? "—" : String(present), note: "حسب سجلات اليوم", icon: CheckCircle2, tone: "green" },
    { title: "المتأخرون", value: loading ? "—" : String(late), note: "حسب حالة سجل الحضور", icon: Clock3, tone: "blue" },
    { title: "لم يسجلوا الانصراف", value: loading ? "—" : String(working), note: "جلسات حضور مفتوحة", icon: Activity, tone: "sand" }
  ];
  const shortcutItems = employeeMode ? [
    { label: "الغداء والاستئذان", detail: "تسجيل خروج وعودة", icon: Coffee, section: "breaks" as Section },
    { label: "طلبات الإجازات", detail: "متابعة طلباتك", icon: CalendarDays, section: "leaves" as Section },
    { label: "العمل الإضافي", detail: "طلبات الساعات الإضافية", icon: Clock3, section: "overtime" as Section },
    { label: "قسائم راتبي", detail: "عرض قسائم الراتب", icon: FileText, section: "myPayslips" as Section }
  ] : canViewFinance ? [
    { label: "إدارة العاملين", detail: "الملفات وأنظمة الأجور", icon: Users, section: "employees" as Section },
    { label: "الحضور والانصراف", detail: "السجل اليومي", icon: Clock3, section: "attendance" as Section },
    { label: "المرتبات", detail: "الحساب والاعتماد والصرف", icon: Wallet, section: "payroll" as Section },
    { label: "الدفتر المالي", detail: "السلف والمسحوبات", icon: BadgeDollarSign, section: "finance" as Section }
  ] : [
    { label: "إدارة العاملين", detail: "ملفات العاملين", icon: Users, section: "employees" as Section },
    { label: "الحضور والانصراف", detail: "السجل اليومي", icon: Clock3, section: "attendance" as Section },
    { label: "الغداء والاستئذان", detail: "الخروج والعودة", icon: Coffee, section: "breaks" as Section },
    { label: "طلبات الإجازات", detail: "المراجعة والمتابعة", icon: CalendarDays, section: "leaves" as Section }
  ];
  const shortcuts = shortcutItems.filter(item =>
    item.section === "attendance" || item.section === "breaks" ||
    (item.section === "employees" && canViewStaff) ||
    (item.section === "finance" && canViewFinance) ||
    (item.section === "payroll" && canViewFinance) ||
    (item.section === "leaves" && (canViewStaff || employeeMode)) ||
    ((item.section === "overtime" || item.section === "myPayslips") && employeeMode)
  );
  const visibleSessions = employeeMode ? (mySession ? [mySession] : []) : sessions;

  return <>
    <div className="welcome-row">
      <div><p className="eyebrow">{employeeMode ? "بوابة العامل" : "نظرة عامة"}</p>
        <h2>{employeeMode ? "مرحباً بك في بوابة الفارس" : "أهلاً بك في نظام الفارس"}</h2>
        <p className="muted">{employeeMode ? "تابع حضورك وطلباتك وقسائم راتبك." : "متابعة العاملين والحضور والإدارة اليومية من مكان واحد."}</p>
      </div>
      <div className="date-chip"><CalendarDays size={17} /><span>{today}</span></div>
    </div>
    <div className="stats-grid">{cards.map(({ title, value, note, icon: Icon, tone }) =>
      <article className="stat-card" key={title}><div className={"stat-icon " + tone}><Icon size={21} /></div>
        <span className="stat-title">{title}</span><strong className="stat-value">{value}</strong><span className="stat-note">{note}</span>
      </article>)}</div>
    {error && <div className="inline-error" role="alert">{error} — تحقق من اتصال الخدمة ثم أعد تحميل الصفحة.</div>}
    <section className="panel dashboard-attendance-panel">
      <div className="panel-heading"><div><h3>{employeeMode ? "حركة حضورك اليوم" : "ملخص الحضور اليوم"}</h3>
        <p>{loading ? "جارٍ تحميل البيانات..." : today + " · " + visibleSessions.length + " سجل"}</p></div>
        <button className="text-button" type="button" onClick={() => onNavigate(employeeMode ? "breaks" : "attendance")}>فتح التفاصيل <ArrowUpRight size={15} /></button>
      </div>
      {loading ? <div className="table-message">جارٍ تحميل سجلات اليوم...</div> :
        visibleSessions.length === 0 ? <EmptyState title={employeeMode ? "لا يوجد سجل حضور اليوم" : "لا توجد سجلات حضور بعد"}
          detail={employeeMode ? "سيظهر سجل حضورك هنا بعد تسجيل الحضور." : "أضف العاملين وحدد الورديات ثم ابدأ تسجيل الحضور."} /> :
        <div className="table-wrap"><table className="employees-table"><thead><tr>
          {!employeeMode && <th>العامل</th>}<th>الحضور</th><th>الانصراف</th><th>الحالة</th><th>الخروج المفتوح</th>
        </tr></thead><tbody>{visibleSessions.slice(0, 8).map(item => <tr key={item.employeeId}>
          {!employeeMode && <td><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></td>}
          <td>{formatDashboardTime(item.checkInUtc)}</td><td>{formatDashboardTime(item.checkOutUtc)}</td>
          <td>{attendanceLabel(item.status)}</td><td>{item.openBreakCount}</td>
        </tr>)}</tbody></table></div>}
    </section>
    <section className="panel quick-panel"><div className="panel-heading"><div><h3>الوصول السريع</h3><p>انتقل مباشرة إلى الوظائف المتاحة لحسابك</p></div></div>
      <div className="quick-actions">{shortcuts.map(({ label, detail, icon: Icon, section }) =>
        <button className="dashboard-shortcut" key={section} type="button" onClick={() => onNavigate(section)}>
          <Icon /><strong>{label}</strong><span>{detail}</span>
        </button>)}
      </div>
    </section>
  </>;
}

function PasswordSettings({ token }: { token: string }) {
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setError(""); setNotice("");
    if (newPassword !== confirmPassword) { setError("كلمة المرور الجديدة وتأكيدها غير متطابقين."); return; }
    setSaving(true);
    try {
      await apiRequest<void>("/api/auth/change-password", token, {
        method: "POST", body: JSON.stringify({ currentPassword, newPassword })
      });
      setCurrentPassword(""); setNewPassword(""); setConfirmPassword("");
      setNotice("تم تغيير كلمة المرور بنجاح. استخدم الكلمة الجديدة عند تسجيل الدخول القادم.");
    } catch (err) {
      setError(err instanceof Error ? err.message : "تعذر تغيير كلمة المرور.");
    } finally { setSaving(false); }
  }

  return <section className="panel account-security-panel">
    <div className="panel-heading"><div><h3>أمان الحساب</h3><p>غيّر كلمة مرور حسابك الإداري ولا تشاركها مع أي شخص.</p></div><ShieldCheck size={20} className="panel-muted-icon" /></div>
    <form className="break-form account-password-form" onSubmit={submit}>
      <label htmlFor="current-password">كلمة المرور الحالية</label>
      <input id="current-password" type="password" autoComplete="current-password" value={currentPassword} onChange={event => setCurrentPassword(event.target.value)} required />
      <label htmlFor="new-password">كلمة المرور الجديدة</label>
      <input id="new-password" type="password" autoComplete="new-password" minLength={12} value={newPassword} onChange={event => setNewPassword(event.target.value)} required />
      <small>استخدم 12 حرفاً على الأقل مع حروف وأرقام ورموز.</small>
      <label htmlFor="confirm-new-password">تأكيد كلمة المرور الجديدة</label>
      <input id="confirm-new-password" type="password" autoComplete="new-password" minLength={12} value={confirmPassword} onChange={event => setConfirmPassword(event.target.value)} required />
      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}
      <button className="primary-button" type="submit" disabled={saving}>{saving ? "جارٍ تغيير كلمة المرور..." : "تغيير كلمة المرور"}</button>
    </form>
  </section>;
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
      && !["overview", "myPayslips", "breaks"].includes(item.id)
      && !(canViewMyPayslips && ["leaves", "overtime"].includes(item.id))) return false;
    if (item.id === "myPayslips") return canViewMyPayslips;
    if (item.id === "breaks") return session?.user.roles.some(role => ["Manager", "Supervisor", "Employee"].includes(role)) ?? false;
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
          {active === "overview" && <Dashboard token={session.accessToken} employeeMode={session.user.roles.includes("Employee")} canViewFinance={canViewFinance} canViewStaff={canViewStaffOperations} onNavigate={setActive} />}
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
          {active === "breaks" && <BreaksPage token={session.accessToken} employeeMode={session.user.roles.includes("Employee")} canViewAll={session.user.roles.includes("Manager") || session.user.roles.includes("Supervisor")} />}
          {active === "attendance" && <AttendancePage
            token={session.accessToken}
            canRecord={session.user.roles.includes("Manager") || session.user.roles.includes("Supervisor")}
          />}
          {active === "settings" && <><SchedulesPage
            token={session.accessToken}
            canManage={session.user.roles.includes("Manager")}
          /><PasswordSettings token={session.accessToken} /></>}
          {!["overview", "employees", "employeeSchedules", "leaves", "overtime", "payroll", "myPayslips", "finance", "reports", "attendance", "breaks", "settings"].includes(active) && <SectionPlaceholder section={current.id} />}
          <footer className="footer"><span>© {new Date().getFullYear()} شركة الفارس</span><span>نظام إدارة العاملين والمرتبات</span><span className="developer-credit">تطوير وبرمجة: <a href="https://abdelrhman-elmsawy.github.io/" target="_blank" rel="noreferrer">Abdelrhman Elmsawy</a></span></footer>
        </div>
      </main>
    </div>
  );
}
