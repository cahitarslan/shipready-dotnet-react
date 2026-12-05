import { mkdtemp, readdir, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';
import { afterAll, beforeAll, describe, expect, test } from 'vitest';
import { findSecrets } from './secret-patterns';

const webRoot = resolve(fileURLToPath(new URL('.', import.meta.url)), '..', '..');
let outDir = '';

async function listFiles(dir: string): Promise<string[]> {
  const entries = await readdir(dir, { withFileTypes: true, recursive: true });
  return entries.filter((e) => e.isFile()).map((e) => join(e.parentPath, e.name));
}

describe('client bundle', () => {
  // Builds a fresh production bundle, so the check can never pass on a stale dist/ folder.
  beforeAll(async () => {
    outDir = await mkdtemp(join(tmpdir(), 'bundle-scan-'));
    await build({ root: webRoot, logLevel: 'silent', build: { outDir, emptyOutDir: true } });
  });

  afterAll(async () => {
    if (outDir) {
      await rm(outDir, { recursive: true, force: true });
    }
  });

  test('SR03_built_bundle_contains_no_credentials', async () => {
    const files = await listFiles(outDir);
    expect(files.some((f) => f.endsWith('.js'))).toBe(true);
    expect(files.some((f) => f.endsWith('.map'))).toBe(false);

    const findings: string[] = [];
    for (const file of files) {
      const text = await readFile(file, 'utf8');
      for (const f of findSecrets(text)) {
        findings.push(`${file}: ${f.rule} (${f.excerpt})`);
      }
    }
    expect(findings).toEqual([]);
  });

  test('the scanner catches planted credentials', () => {
    // Built at runtime so the repository itself never contains a credential-shaped literal.
    const planted = [
      'const k = "' + 'AKIA' + 'Q3EGWRPZ7XNM4TJD' + '";',
      'headers: { "X-Api-' + 'Key": k }',
      'apiKey: "' + 'w9Rk2LmQ7xTz4VbN8cHd' + '"',
      'Host=db;Pass' + 'word=hunter2hunter2',
    ];
    for (const sample of planted) {
      expect(findSecrets(sample).length, sample).toBeGreaterThan(0);
    }
  });
});
