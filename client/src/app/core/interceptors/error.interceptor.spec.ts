import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { throwError } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ApiError } from '../models/api-error.model';
import { errorInterceptor } from './error.interceptor';

function intercept(response: HttpErrorResponse): Promise<ApiError> {
  return new Promise((resolve, reject) => {
    errorInterceptor({ url: '/api/makes' } as never, () => throwError(() => response)).subscribe({
      next: () => reject(new Error('the interceptor should have surfaced an error')),
      error: resolve,
    });
  });
}

describe('errorInterceptor', () => {
  it('turns a 429 into a message telling the user how long to wait', async () => {
    const apiError = await intercept(
      new HttpErrorResponse({
        status: 429,
        headers: new HttpHeaders({ 'Retry-After': '30' }),
        error: { title: 'Too many requests' },
      }),
    );

    expect(apiError.status).toBe(429);
    expect(apiError.message).toBe('Too many requests. Please wait 30 seconds and try again.');
  });

  it('still explains a 429 when Retry-After is not readable', async () => {
    const apiError = await intercept(
      new HttpErrorResponse({ status: 429, error: { title: 'Too many requests' } }),
    );

    expect(apiError.message).toBe('Too many requests. Please slow down and try again shortly.');
  });

  it('keeps the singular form for a one-second wait', async () => {
    const apiError = await intercept(
      new HttpErrorResponse({ status: 429, headers: new HttpHeaders({ 'Retry-After': '1' }) }),
    );

    expect(apiError.message).toContain('1 second ');
  });
});
