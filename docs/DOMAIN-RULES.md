# Domain Rules — Approved Baseline

## Employment and compensation
- Each employee has an effective-dated compensation policy.
- Supported wage types: monthly, daily, hourly.
- Work schedules can inherit company defaults or override them per employee.
- Historical payroll calculations must use the policy version effective for the payroll period.

## Attendance
- Attendance can be recorded by the employee or an authorized staff member.
- Shared-device employee actions require an individual PIN; supervisors may record actions with their own authenticated identity.
- Store event timestamps in UTC and render them using `Africa/Cairo`.
- Support multiple work sessions and overnight shifts.
- Never silently overwrite an event. Corrections require a reason and an audit record.

## Breaks and permissions
- Lunch, personal permission, official mission, and other exits are distinct categories.
- Each interval has start/end events and a paid/unpaid classification.
- Open intervals must be flagged; they must not be silently treated as completed.

## Late arrival and overtime
- Late deductions follow the employee's active policy, including any grace period and deduction basis.
- Overtime is recorded separately and becomes payable only after approval.
- Overtime rate can be standard hourly, multiplier-based, fixed amount, or unpaid according to the employee policy.

## Payroll and finance
- Payroll is calculated on the server and persisted as a versioned snapshot.
- Manager approval is required before payroll becomes payable.
- Advances, withdrawals, deductions, bonuses, settlements, and payments are distinct transaction types.
- Approved financial transactions are immutable; corrections use reversal/adjustment entries.
- Partial payments are supported. Outstanding balance equals approved net payable less allocated actual payments.
- A transaction must not be settled or deducted twice.

## Security and audit
- Employees can access only their own permitted records.
- Accountants may prepare and review payroll but cannot perform final manager approval.
- Every sensitive mutation records actor, timestamp, entity, action, reason, and relevant before/after values.
