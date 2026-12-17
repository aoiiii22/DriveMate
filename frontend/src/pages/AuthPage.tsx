import { usePageTitle } from '../lib/usePageTitle';
import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { Eye, EyeOff, Gift, Info, Lock, Mail, User } from 'lucide-react';
import { useAuth } from '../auth';
import { useToast } from '../toast';
import { Logo } from '../components/Logo';
import { canOpen, homePath } from '../components/shell/nav';

/**
 * /login and /register share one card. Both forms stay on the page and a purple panel
 * slides from one side to the other when you switch (see the .auth-* rules in polish.css).
 * "?next=/cars/4" sends the user back to where they were after signing in.
 */
export function AuthPage({ mode }: { mode: 'login' | 'register' }) {
  usePageTitle(mode === 'login' ? 'Log in' : 'Sign up', mode === 'login' ? 'Log in to DriveMate to book cars, manage trips and chat with owners.' : 'Create a free DriveMate account to rent cars from trusted local owners, with or without a driver.');
  const { login, register } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  // Only allow paths inside this site (starting with a single "/"), never an outside URL.
  const rawNext = params.get('next') ?? '/';
  const next = rawNext.startsWith('/') && !rawNext.startsWith('//') ? rawNext : '/';

  const [fullName, setFullName] = useState('');
  // Invite links look like /register?ref=JHODEL4821: the code is filled in for them.
  const [referralCode, setReferralCode] = useState(params.get('ref') ?? '');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      const user = mode === 'login' ? await login(email, password) : await register(fullName, email, '', password, referralCode);
      toast(mode === 'login' ? 'Welcome back!' : 'Account created. Welcome to DriveMate!');
      // Go back to the page they came from, but only if this account may open it.
      // Otherwise (or with no page to go back to) open this role's own dashboard.
      navigate(next !== '/' && canOpen(next, user) ? next : homePath(user), { replace: true });
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  const nextQuery = next !== '/' ? `?next=${encodeURIComponent(next)}` : '';
  /**
   * Each field has a visible label above it (placeholders vanish while typing, labels don't).
   * The sign-up version shows the password rule under the field: the same rule the server checks
   * (ASP.NET Identity: 8+ characters, upper- and lowercase letter, number and symbol).
   */
  const passwordField = (forSignUp: boolean) => (
    <div className="auth-group">
      <label className="auth-label" htmlFor={forSignUp ? 'su-password' : 'li-password'}>Password</label>
      <div className="auth-field">
        <Lock className="ico" aria-hidden="true" />
        <input id={forSignUp ? 'su-password' : 'li-password'} type={showPassword ? 'text' : 'password'} required
          placeholder={forSignUp ? 'Create a password' : 'Your password'}
          minLength={forSignUp ? 8 : undefined} aria-describedby={forSignUp ? 'password-tip' : undefined}
          autoComplete={forSignUp ? 'new-password' : 'current-password'}
          value={password} onChange={(e) => setPassword(e.target.value)} />
        <button type="button" className="auth-eye" onClick={() => setShowPassword(!showPassword)}
          aria-label={showPassword ? 'Hide password' : 'Show password'}>
          {showPassword ? <Eye className="ico" aria-hidden="true" /> : <EyeOff className="ico" aria-hidden="true" />}
        </button>
      </div>
      {forSignUp && (
        <p id="password-tip" className="auth-help"><Info className="ico" aria-hidden="true" /> At least 8 characters, with an uppercase and a lowercase letter, a number and a symbol.</p>
      )}
    </div>
  );
  const emailField = (id: string) => (
    <div className="auth-group">
      <label className="auth-label" htmlFor={id}>Email</label>
      <div className="auth-field">
        <Mail className="ico" aria-hidden="true" />
        <input id={id} type="email" required placeholder="you@example.com" autoComplete="email" inputMode="email"
          value={email} onChange={(e) => setEmail(e.target.value)} />
      </div>
    </div>
  );
  const hint = next !== '/' && <p className="hint">{mode === 'login' ? 'Log in' : 'Sign up'} to continue. Your booking details are kept.</p>;

  return (
    <main className="auth-page">
      <div className={`auth-shell ${mode}`}>
        <form className="auth-pane pane-login" onSubmit={submit} inert={mode !== 'login'}>
          <Logo size={44} />
          <h1>Log in</h1>
          {hint}
          {emailField('li-email')}
          {passwordField(false)}
          {mode === 'login' && error && <p className="error" role="alert">{error}</p>}
          <button className="primary" disabled={saving}>{saving ? 'Please wait…' : 'Log in'}</button>
          <p className="hint">Demo: customer@drivemate.local (password in README)</p>
        </form>

        <form className="auth-pane pane-register" onSubmit={submit} inert={mode !== 'register'}>
          <Logo size={44} />
          <h1>Sign up</h1>
          {hint}
          <div className="auth-group">
            <label className="auth-label" htmlFor="su-name">Full name</label>
            <div className="auth-field">
              <User className="ico" aria-hidden="true" />
              <input id="su-name" required maxLength={100} placeholder="e.g. Juan Dela Cruz" autoComplete="name"
                value={fullName} onChange={(e) => setFullName(e.target.value)} />
            </div>
          </div>
          {emailField('su-email')}
          {passwordField(true)}
          <div className="auth-group">
            <label className="auth-label" htmlFor="su-ref">Invite code <span className="muted">(optional, ₱200 off your first trip)</span></label>
            <div className="auth-field">
              <Gift className="ico" aria-hidden="true" />
              <input id="su-ref" maxLength={20} placeholder="e.g. JUAN1234" autoComplete="off"
                value={referralCode} onChange={(e) => setReferralCode(e.target.value.toUpperCase())} />
            </div>
          </div>
          {mode === 'register' && error && <p className="error" role="alert">{error}</p>}
          <button className="primary" disabled={saving}>{saving ? 'Please wait…' : 'Sign up'}</button>
        </form>

        <aside className="auth-panel">
          {/* Steering wheel: turns when the panel slides between log in and sign up (see .panel-wheel in polish.css) */}
          <svg className="panel-wheel" viewBox="0 0 60 60" aria-hidden="true">
            <circle cx="30" cy="30" r="24" fill="none" stroke="#fff" strokeWidth="5" />
            <path d="M30 30 11 19M30 30 49 19M30 30V52" stroke="#fff" strokeWidth="4.5" strokeLinecap="round" />
            <circle cx="30" cy="30" r="5.5" fill="#fff" />
            <rect x="27" y="3.5" width="6" height="10" rx="3" fill="#DB2777" />
          </svg>
          <div className="panel-text for-login">
            <h2>Hello, Welcome!</h2>
            <p>Don't have an account?</p>
            <Link className="panel-btn" to={`/register${nextQuery}`} replace tabIndex={mode === 'login' ? 0 : -1}>Sign up</Link>
          </div>
          <div className="panel-text for-register">
            <h2>Welcome back!</h2>
            <p>Already have an account?</p>
            <Link className="panel-btn" to={`/login${nextQuery}`} replace tabIndex={mode === 'register' ? 0 : -1}>Log in</Link>
          </div>
        </aside>
      </div>
    </main>
  );
}
