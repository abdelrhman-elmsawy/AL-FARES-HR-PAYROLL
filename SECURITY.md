# Security Policy

## Project Status and Supported Versions

AL FARES HR & Payroll is under active development. There are currently no formal, tagged releases or long-term-support branches.

| Version | Security support |
| --- | --- |
| Latest commit on `main` | Best-effort security fixes and review |
| Older commits, forks, and untagged local copies | Not supported |
| Future tagged releases | Support policy will be documented when releases are published |

The project must not be treated as production-ready solely because it is publicly accessible. Review the deployment, access controls, backup and recovery procedures, and security configuration before using it with real employee or payroll information.

## Reporting a Vulnerability

Please report suspected security vulnerabilities privately. **Do not open a public GitHub issue, discussion, or pull request for an unpatched vulnerability.**

1. Preferred: open the repository's **Security** tab and use **Advisories → Report a vulnerability** if private vulnerability reporting is available.
2. If that option is unavailable, use the contact method listed on the repository maintainer's [GitHub profile](https://github.com/abdelrhman-elmsawy) to request a private reporting channel. Do not post exploit details publicly.

Please include, where possible:

- A concise description of the vulnerability and its potential impact.
- The affected area (for example, frontend, API endpoint, authentication, authorization, or deployment configuration).
- The affected commit, version, or environment.
- Clear reproduction steps and a minimal proof of concept that does not access or modify other people's data.
- Any suggested mitigation, if known.

You do not need to provide sensitive data to demonstrate a vulnerability. Redact secrets and personal information before sending a report.

## Scope and Responsible Testing

The following areas are particularly important to this application:

- Authentication, password handling, JWT validation, and session security.
- Role-based authorization and company/tenant data isolation.
- Exposure or unauthorized modification of employee profiles, attendance, leave, payroll, payslips, advances, deductions, and financial records.
- Input validation, injection, file handling, and API abuse.
- Secrets, environment variables, database access, deployment configuration, and vulnerable dependencies.

Please follow these rules while investigating:

- Test only in a local environment you control or in an environment for which you have explicit authorization.
- Do not access, copy, alter, or delete real employee, customer, payroll, or financial data.
- Do not attempt privilege escalation against accounts that you do not own or have permission to test.
- Do not perform denial-of-service, destructive, social-engineering, phishing, or physical attacks.
- Do not publish credentials, JWTs, connection strings, database dumps, personal information, or a working exploit for an unresolved issue.
- Stop testing and report the issue privately as soon as you have enough evidence to explain it.

## What to Expect

Reports will be reviewed and, where possible, validated and addressed in coordination with the reporter. Please allow reasonable time for investigation and remediation before making a vulnerability public.

There is currently no guaranteed response-time commitment, service-level agreement, or bug-bounty program. A report does not authorize testing beyond the scope described above.

## Disclosure

Please coordinate public disclosure with the maintainer. Avoid publishing technical details that would enable exploitation while the issue remains unresolved. Once a fix or mitigation is available, the maintainer and reporter can agree on appropriate disclosure details and timing.
