import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { afterEach, expect, it, vi } from 'vitest';
import { QuestionType } from '@morwalpizvideo/models';
import { ToastProvider } from '@components/ToastNotification';
import Component from './Component';

vi.mock('@/router/asyncData', () => ({ useResolvedLoaderData: () => null }));

afterEach(cleanup);

it('saves a Number question with the correct discriminator', async () => {
  const submittedQuestions = vi.fn();
  const action = vi.fn(async ({ request }: { request: Request }) => {
    const data = await request.formData();
    submittedQuestions(JSON.parse(String(data.get('questions'))));
    return { success: false };
  });
  const router = createMemoryRouter(
    [{ path: '/customforms/new', Component, action }],
    { initialEntries: ['/customforms/new'] }
  );
  const user = userEvent.setup();
  render(<ToastProvider><RouterProvider router={router} /></ToastProvider>);

  await user.type(screen.getByLabelText('Title*'), 'Test');
  await user.type(screen.getByLabelText('URL*'), 'test');
  await user.click(screen.getByRole('button', { name: /Add Question/ }));
  await user.type(screen.getByLabelText('Question Text*'), 'Amount');
  await user.selectOptions(screen.getByLabelText('Question Type*'), String(QuestionType.Number));
  await user.click(screen.getByRole('button', { name: 'Create' }));

  await waitFor(() => expect(submittedQuestions).toHaveBeenCalledWith([
    expect.objectContaining({ _t: 'NumberQuestion', questionType: QuestionType.Number }),
  ]));
  router.dispose();
});
