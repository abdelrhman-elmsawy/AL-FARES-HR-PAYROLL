export type LoginResponse = {
  accessToken: string;
  tokenType: "Bearer";
  expiresAtUtc: string;
  user: { id: string; username: string; companyId?: string; employeeId?: string | null; roles: string[] };
};

export type WageType = "monthly" | "weekly" | "daily" | "hourly";
export type PayCycle = "all" | "monthly" | "weekly" | "biWeekly";
export type EmployeePayCycle = "monthly" | "weekly" | "biWeekly";

export type Employee = {
  id: string;
  employeeCode: string;
  fullName: string;
  phoneNumber: string | null;
  hireDate: string;
  status: "active" | "suspended" | "terminated";
  hasLoginAccount: boolean;
  loginAccountActive: boolean | null;
  currentWageType?: WageType | null;
  currentPayCycle?: EmployeePayCycle | null;
};

export type SalaryRuleDetails = {
  id: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  wageType: WageType;
  monthlySalary: number | null;
  weeklySalary: number | null;
  dailyRate: number | null;
  hourlyRate: number | null;
  monthlyDayDivisor: number | null;
  weeklyDayDivisor: number | null;
  dailyHours: number | null;
  payCycle: EmployeePayCycle;
  lateDeductionMode: "recordOnly" | "perMinute" | "perHour" | "fixedAmount";
  lateDeductionRate: number | null;
  graceMinutes: number;
  absenceDeductionMode: "recordOnly" | "perScheduledDay" | "fixedAmount";
  absenceDeductionRate: number | null;
  overtimeMode: "unpaid" | "standardHourly" | "multiplier" | "fixedAmount";
  overtimeRate: number | null;
  overtimeMultiplier: number | null;
  lunchIsPaid: boolean;
  personalPermissionIsPaid: boolean;
  requiresOvertimeApproval: boolean;
};

export type EmployeeDetails = {
  id: string;
  employeeCode: string;
  fullName: string;
  phoneNumber: string | null;
  hireDate: string;
  status: "active" | "suspended" | "terminated";
  salaryRules: SalaryRuleDetails[];
};

const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ?? "").replace(/\/+$/, "");

function apiUrl(path: string): string {
  const normalizedPath = path.startsWith("/") ? path : `/${path}`;
  return `${API_BASE_URL}${normalizedPath}`;
}

export class ApiError extends Error {
  constructor(public readonly status: number, message: string) {
    super(message);
    this.name = "ApiError";
  }
}

async function readError(response: Response): Promise<string> {
  try {
    const body = await response.json() as {
      message?: string;
      title?: string;
      detail?: string;
      errors?: Record<string, string[]>;
    };
    const validationMessages = body.errors
      ? Object.values(body.errors).flat().filter(Boolean).join(" ")
      : "";
    return body.message || validationMessages || body.detail || body.title || `تعذر إتمام الطلب (HTTP ${response.status}).`;
  } catch {
    return `تعذر إتمام الطلب (HTTP ${response.status}).`;
  }
}

export async function apiRequest<T>(
  path: string,
  token: string,
  init: RequestInit = {}
): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set("Accept", "application/json");
  headers.set("Authorization", `Bearer ${token}`);
  if (init.body && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }

  const response = await fetch(apiUrl(path), { ...init, headers });
  if (!response.ok) {
    throw new ApiError(response.status, await readError(response));
  }
  if (response.status === 204) return undefined as T;
  return await response.json() as T;
}

export async function login(username: string, password: string): Promise<LoginResponse> {
  const response = await fetch(apiUrl("/api/auth/login"), {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify({ username, password })
  });

  if (!response.ok) {
    if (response.status === 401) {
      throw new ApiError(401, "اسم المستخدم أو كلمة المرور غير صحيحة، أو الحساب موقوف.");
    }
    throw new ApiError(response.status, await readError(response));
  }

  return await response.json() as LoginResponse;
}
