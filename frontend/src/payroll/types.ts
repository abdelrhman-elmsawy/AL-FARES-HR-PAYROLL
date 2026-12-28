import { PayCycle } from "../api";
import { formatCairoDateTime, getCairoDate } from "../dateUtils";

export type PayrollStatus = "draft" | "calculated" | "reviewed" | "approved" | "partiallyPaid" | "paid" | "cancelled";

export const PAY_CYCLE_LABELS: Record<PayCycle, string> = {
  all: "كل العاملين",
  weekly: "أسبوعي",
  biWeekly: "نصف شهري",
  monthly: "شهري"
};

export type PayrollLineType =
  | "baseWage" | "overtime" | "bonus" | "lateDeduction" | "absenceDeduction"
  | "permissionDeduction" | "advanceSettlement" | "withdrawal" | "otherDeduction" | "adjustment";

export type Direction = "addsToEmployeeBalance" | "reducesEmployeeBalance";

export type PaymentMethod = "cash" | "bankTransfer" | "mobileWallet" | "cheque" | "other";

export type PayrollPeriod = {
  id: string;
  startsOn: string;
  endsOn: string;
  status: PayrollStatus;
  employeeCount: number;
  grossEarnings: number;
  totalDeductions: number;
  netPayable: number;
  paidAmount: number;
  createdAtUtc: string;
  approvedAtUtc: string | null;
  payCycle: PayCycle;
};

export type PayrollLine = {
  id: string;
  type: PayrollLineType;
  direction: Direction;
  amount: number;
  description: string;
  sourceReference: string | null;
};

export type PayrollPayment = {
  id: string;
  amount: number;
  paidAtUtc: string;
  paymentMethod: string;
  referenceNumber: string | null;
};

export type PayrollItem = {
  id: string;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  grossEarnings: number;
  totalDeductions: number;
  netPayable: number;
  paidAmount: number;
  balanceDue: number;
  policySnapshotJson: string;
  lines: PayrollLine[];
  payments: PayrollPayment[];
};

export type PayrollPeriodDetails = {
  id: string;
  startsOn: string;
  endsOn: string;
  status: PayrollStatus;
  createdByUserId: string;
  createdAtUtc: string;
  approvedByManagerUserId: string | null;
  approvedAtUtc: string | null;
  items: PayrollItem[];
  payCycle: PayCycle;
};

export const STATUS_LABELS: Record<PayrollStatus, string> = {
  draft: "مسودة",
  calculated: "تم الحساب",
  reviewed: "تمت المراجعة",
  approved: "معتمدة",
  partiallyPaid: "مدفوعة جزئيًا",
  paid: "مدفوعة",
  cancelled: "ملغاة"
};

export const LINE_LABELS: Record<PayrollLineType, string> = {
  baseWage: "الأجر الأساسي",
  overtime: "عمل إضافي",
  bonus: "مكافأة",
  lateDeduction: "خصم تأخير",
  absenceDeduction: "خصم غياب",
  permissionDeduction: "خصم استئذان / راحة",
  advanceSettlement: "تسوية سُلفة",
  withdrawal: "مسحوبات",
  otherDeduction: "خصم آخر",
  adjustment: "تسوية"
};

export const PAYMENT_METHODS: { value: PaymentMethod; label: string }[] = [
  { value: "cash", label: "نقدي" },
  { value: "bankTransfer", label: "تحويل بنكي" },
  { value: "mobileWallet", label: "محفظة إلكترونية" },
  { value: "cheque", label: "شيك" },
  { value: "other", label: "أخرى" }
];

export const cairoDate = getCairoDate;
export const formatDateTime = formatCairoDateTime;

export function money(value: number) {
  return value.toLocaleString("ar-EG", {
    minimumFractionDigits: 2, maximumFractionDigits: 2
  }) + " ج.م";
}

export function formatDate(value: string) {
  const [year, month, day] = value.slice(0, 10).split("-").map(Number);
  return new Intl.DateTimeFormat("ar-EG", {
    year: "numeric", month: "short", day: "numeric"
  }).format(new Date(year, month - 1, day));
}

export function methodLabel(value: string) {
  const normalized = value.trim().toLowerCase();
  const labels: Record<string, string> = {
    cash: "نقدي",
    "bank transfer": "تحويل بنكي",
    banktransfer: "تحويل بنكي",
    "mobile wallet": "محفظة إلكترونية",
    mobilewallet: "محفظة إلكترونية",
    cheque: "شيك",
    other: "أخرى"
  };
  return labels[normalized]
    ?? PAYMENT_METHODS.find(method => method.value === value)?.label
    ?? value;
}
