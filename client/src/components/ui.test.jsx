import { describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { Pagination, StatusBadge } from './ui';
import PermissionMatrix from './PermissionMatrix';

describe('ui components', () => {
  it('renders status badges with readable labels', () => {
    render(<StatusBadge status="InReview" />);
    expect(screen.getByText('In Review')).toBeInTheDocument();
  });

  it('paginates', () => {
    const onChange = vi.fn();
    render(<Pagination page={1} pageSize={10} total={35} onChange={onChange} />);
    expect(screen.getByText('Showing 1–10 of 35')).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText('Next'));
    expect(onChange).toHaveBeenCalledWith(2);
  });

  it('permission matrix adds View when another right is granted', () => {
    const onChange = vi.fn();
    const modules = [{ key: 'Tasks', name: 'Task Management', actions: ['View', 'Add', 'Edit'] }];
    render(<PermissionMatrix modules={modules} value={{}} onChange={onChange} />);
    fireEvent.click(screen.getByLabelText('Task Management Add'));
    expect(onChange).toHaveBeenCalledWith({ Tasks: expect.arrayContaining(['Add', 'View']) });
  });
});
