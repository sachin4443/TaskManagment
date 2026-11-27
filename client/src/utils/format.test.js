import { describe, expect, it } from 'vitest';
import { dueLabel, formatBytes, fromLocalInput, passwordProblems, statusLabel, toLocalInput } from './format';
import { errorMessage } from '../api/client';

describe('format utils', () => {
  it('labels statuses', () => {
    expect(statusLabel('InProgress')).toBe('In Progress');
    expect(statusLabel('OnHold')).toBe('On Hold');
    expect(statusLabel('Completed')).toBe('Completed');
  });

  it('formats bytes', () => {
    expect(formatBytes(512)).toBe('512 B');
    expect(formatBytes(2048)).toBe('2.0 KB');
    expect(formatBytes(5 * 1024 * 1024)).toBe('5.0 MB');
  });

  it('validates password policy like the server', () => {
    expect(passwordProblems('short')).toContain('at least 8 characters');
    expect(passwordProblems('alllowercase1')).toContain('an uppercase letter');
    expect(passwordProblems('Valid123')).toHaveLength(0);
  });

  it('round-trips datetime-local values', () => {
    const iso = new Date(2026, 0, 15, 9, 30).toISOString();
    expect(fromLocalInput(toLocalInput(iso))).toBe(iso);
    expect(fromLocalInput('')).toBeNull();
  });

  it('describes due dates', () => {
    expect(dueLabel(new Date(Date.now() - 5 * 86400000).toISOString())).toMatch(/overdue/);
    expect(dueLabel(new Date(Date.now() + 5 * 86400000).toISOString())).toMatch(/due in/);
    expect(dueLabel(new Date().toISOString(), true)).toBe('');
  });
});

describe('errorMessage', () => {
  it('reads custom and validation problem payloads', () => {
    expect(errorMessage({ message: 'Boom' }, 'x')).toBe('Boom');
    expect(errorMessage({ title: 'Bad', errors: { Email: ['Email is invalid.'] } }, 'x')).toBe('Email is invalid.');
    expect(errorMessage(null, 'fallback')).toBe('fallback');
  });
});
