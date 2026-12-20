import { FormEvent, useState } from "react";
import { ArrowLeft, Eye, EyeOff, ShieldCheck } from "lucide-react";
import { ApiError, login, LoginResponse } from "./api";

type LoginPageProps = {
  onLogin: (session: LoginResponse) => void;
};

export default function LoginPage({ onLogin }: LoginPageProps) {
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");
    setLoading(true);
    try {
      const session = await login(username.trim(), password);
      onLogin(session);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر الاتصال بالخادم. تأكد من تشغيل النظام وحاول مرة أخرى.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <main className="login-shell" dir="rtl">
      <div className="login-decoration login-decoration-one" />
      <div className="login-decoration login-decoration-two" />
      <section className="login-card">
        <div className="login-brand">
          <div className="login-logo"><img src={`${import.meta.env.BASE_URL}brand/logo.svg`} alt="شعار شركة الفارس" /></div>
          <span className="login-company">شركة الفارس</span>
          <span className="login-subtitle">للتجارة واستيراد الأدوات المنزلية</span>
        </div>
        <div className="login-heading">
          <span className="login-eyebrow">نظام الإدارة الداخلي</span>
          <h1>مرحباً بعودتك</h1>
          <p>سجّل الدخول للوصول إلى لوحة إدارة العاملين والمرتبات.</p>
        </div>
        <form className="login-form" onSubmit={handleSubmit}>
          <label htmlFor="username">اسم المستخدم</label>
          <input
            id="username"
            autoComplete="username"
            value={username}
            onChange={(event) => setUsername(event.target.value)}
            placeholder="أدخل اسم المستخدم"
            required
            maxLength={256}
          />
          <label htmlFor="password">كلمة المرور</label>
          <div className="password-field">
            <input
              id="password"
              type={showPassword ? "text" : "password"}
              autoComplete="current-password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              placeholder="أدخل كلمة المرور"
              required
            />
            <button type="button" className="password-toggle" onClick={() => setShowPassword((value) => !value)} aria-label={showPassword ? "إخفاء كلمة المرور" : "إظهار كلمة المرور"}>
              {showPassword ? <EyeOff size={18} /> : <Eye size={18} />}
            </button>
          </div>
          {error && <div className="login-error" role="alert">{error}</div>}
          <button className="login-submit" type="submit" disabled={loading}>
            {loading ? "جارٍ تسجيل الدخول..." : "تسجيل الدخول"}
            {!loading && <ArrowLeft size={18} />}
          </button>
        </form>
        <div className="login-security"><ShieldCheck size={16} /><span>اتصال محمي • الوصول حسب الصلاحيات</span></div>
      </section>
      <footer className="login-footer"><span>© {new Date().getFullYear()} شركة الفارس — جميع الحقوق محفوظة</span><span className="developer-credit">تطوير وبرمجة: <a href="https://abdelrhman-elmsawy.github.io/" target="_blank" rel="noreferrer">Abdelrhman Elmsawy</a></span></footer>
    </main>
  );
}
