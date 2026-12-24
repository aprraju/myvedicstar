import type { Problem } from '../support/answers.ts';
import { answer, badToken, expect, target, test, User } from '../support/fixtures.ts';
import { email } from '../support/samples.ts';

/** Email is switched off in local runs and refused by the client on live, so these tests can never send one. */
const SEND = '/api/v1/email/send';
const OLD = '/api/email/send';
/** The API allows five messages in five minutes for each user, and refused ones count. */
const LIMIT = 5;

test.skip(target.name === 'live', 'sends email, so it never runs on live');

for (const [name, changes, field, message] of [
  ['no email address', { email: '' }, 'Email', 'required'],
  ['a wrong email address', { email: 'nobody' }, 'Email', 'not a valid'],
  ['no subject', { subject: '' }, 'Subject', 'required'],
  ['a message that is too long', { message: 'x'.repeat(4001) }, 'Message', 'maximum length'],
  ['a line break in the subject', { subject: 'Hello\nBcc: a@example.com' }, '', 'without control characters'],
  ['an unknown type', { type: 'Spam' }, '', 'Choose Feedback'],
  ['a phone number that is too short', { phoneNumber: '12' }, '', 'phone number'],
] as const)
  test(`${name} is refused`, async ({ user }) => {
    const problem = await answer<Problem>(
      400,
      user.api.request('POST', SEND, { body: { ...email, ...changes } }),
    );
    expect(field ? problem.errors?.[field]?.join() : problem.detail).toContain(message);
  });

test('an unknown field is refused', async ({ user }) => {
  await answer(400, user.api.request('POST', SEND, { body: { ...email, bcc: 'a@example.com' } }));
});

test('anyone may write, but a bad token never counts as nobody', async ({ anonymous }) => {
  await answer(503, anonymous.request('POST', SEND, { body: email, token: null }));
  await answer(401, anonymous.request('POST', SEND, { body: email, token: badToken('expired') }));
  await answer(403, anonymous.request('POST', SEND, { body: email, token: badToken('wrongScope') }));
});

test('the limit holds for both addresses together, and for each user alone', async ({ user }) => {
  for (let count = 0; count < LIMIT; count++)
    await answer(400, user.api.request('POST', count % 2 ? OLD : SEND, { body: { ...email, type: 'Spam' } }));
  await answer<Problem>(429, user.api.request('POST', SEND, { body: email }));
  await answer(503, (await User.create()).api.request('POST', SEND, { body: email }));
});
