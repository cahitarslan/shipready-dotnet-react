// Patterns for credentials that must never reach a browser bundle (SR-03). Deliberately broad:
// a false positive costs a look, a miss ships a key to every visitor.

export interface SecretFinding {
  rule: string;
  excerpt: string;
}

const RULES: { rule: string; pattern: RegExp }[] = [
  { rule: 'private-key', pattern: /-----BEGIN [A-Z ]*PRIVATE KEY-----/g },
  { rule: 'aws-access-key', pattern: /\b(?:AKIA|ASIA)[A-Z0-9]{16}\b/g },
  { rule: 'jwt', pattern: /\beyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}/g },
  { rule: 'stripe-key', pattern: /\b[sr]k_(?:live|test)_[A-Za-z0-9]{16,}/g },
  { rule: 'github-token', pattern: /\bgh[pousr]_[A-Za-z0-9]{36,}/g },
  { rule: 'slack-token', pattern: /\bxox[abposr]-[A-Za-z0-9-]{10,}/g },
  { rule: 'connection-string-password', pattern: /\b(?:password|pwd)=[^;"'\s]{4,}/gi },
  { rule: 'static-api-key-header', pattern: /["'`]x-api-key["'`]/gi },
  {
    rule: 'assigned-secret',
    pattern: /\b(?:api[_-]?key|apikey|secret|client[_-]?secret|access[_-]?token|auth[_-]?token|password)["']?\s*[:=]\s*["'`][A-Za-z0-9+/_\-=]{16,}["'`]/gi,
  },
];

export function findSecrets(text: string): SecretFinding[] {
  const findings: SecretFinding[] = [];
  for (const { rule, pattern } of RULES) {
    for (const match of text.matchAll(pattern)) {
      findings.push({ rule, excerpt: match[0].slice(0, 12) + '...' });
    }
  }
  return findings;
}
