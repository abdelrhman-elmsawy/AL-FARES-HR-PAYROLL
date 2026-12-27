import { FormEvent, useState } from "react";
import { ArrowLeft, Eye, EyeOff, LockKeyhole, ShieldCheck } from "lucide-react";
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
      setError(
        err instanceof ApiError
          ? err.message
          : "تعذر الاتصال بالخادم. تحقق من الشبكة وحاول مرة أخرى."
      );
    } finally {
      setLoading(false);
    }
  }

  return (
    <main className="login-shell" dir="rtl">
      <section className="login-card" aria-labelledby="login-title">
        <div className="login-brand">
          <div className="login-logo">
            <img src={`${import.meta.env.BASE_URL}brand/logo.svg`} alt="شعار شركة الفارس" />
          </div>
          <div className="login-brand-copy">
            <span className="login-company">شركة الفارس</span>
            <span className="login-subtitle">إدارة العاملين والحضور والمرتبات</span>
          </div>
        </div>

        <div className="login-heading">
          <h1 id="login-title">تسجيل الدخول</h1>
          <p>أدخل بيانات حسابك للوصول إلى لوحة العمل.</p>
        </div>

        <form className="login-form" onSubmit={handleSubmit}>
          <div className="login-field">
            <label htmlFor="username">اسم المستخدم</label>
            <input
              id="username"
              autoComplete="username"
              value={username}
              onChange={(event) => setUsername(event.target.value)}
              placeholder="مثال: ahmed.hr"
              required
              maxLength={256}
            />
          </div>

          <div className="login-field">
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
              <button
                type="button"
                className="password-toggle"
                onClick={() => setShowPassword((value) => !value)}
                aria-label={showPassword ? "إخفاء كلمة المرور" : "إظهار كلمة المرور"}
                aria-pressed={showPassword}
              >
                {showPassword ? <EyeOff size={18} /> : <Eye size={18} />}
              </button>
            </div>
          </div>

          {error && (
            <div className="login-error" role="alert">
              <LockKeyhole size={16} aria-hidden="true" />
              <span>{error}</span>
            </div>
          )}

          <button className="login-submit" type="submit" disabled={loading}>
            <span>{loading ? "جارٍ الدخول..." : "تسجيل الدخول"}</span>
            {!loading && <ArrowLeft size={18} aria-hidden="true" />}
          </button>
        </form>

        <div className="login-security">
          <ShieldCheck size={16} aria-hidden="true" />
          <span>وصول محمي حسب صلاحيات الحساب</span>
        </div>
      </section>

      <footer className="login-footer">
        <span>© {new Date().getFullYear()} شركة الفارس</span>
        <span className="developer-credit">
          تطوير وبرمجة:{" "}
          <a href="https://abdelrhman-elmsawy.github.io/" target="_blank" rel="noreferrer">
            Abdelrhman Elmsawy
          </a>
        </span>
      </footer>
    </main>
  );
}
