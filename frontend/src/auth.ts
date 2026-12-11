import { createContext, useContext } from 'react';
import type { AuthResponse, User } from './types';

/**
 * "Context" lets any component read the signed-in user without passing it
 * down through every level. AuthProvider (AuthProvider.tsx) fills it in.
 */
export interface AuthState {
  user: User | null;
  loading: boolean;
  /** Both resolve with the signed-in user, so the caller knows which dashboard to open. */
  login: (email: string, password: string) => Promise<User>;
  register: (fullName: string, email: string, phoneNumber: string, password: string, referralCode?: string) => Promise<User>;
  logout: () => void;
  /** Use a fresh session from the server (e.g. after editing the profile, the name inside the token changes). */
  applySession: (session: AuthResponse) => void;
  /** Super admin: switch to the "view as" session the server returned. */
  startViewAs: (session: AuthResponse) => void;
  /** Leave "view as" and become the super admin again. */
  stopViewAs: () => Promise<void>;
}

/**
 * Does this account have the role? Checks every role, not just the main one, so someone who is
 * both an Owner and a Driver can open both dashboards. (A session saved before `roles` existed
 * has no list, so it falls back to the main role.)
 */
export const hasRole = (user: User | null, role: User['role']) =>
  !!user && (user.roles?.includes(role) ?? user.role === role);

/** Super admins also have the Admin role, so they can use every Admin page. */
export const isAdmin = (user: User | null) => hasRole(user, 'Admin') || hasRole(user, 'SuperAdmin');

export const AuthContext = createContext<AuthState | null>(null);

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside <AuthProvider>.');
  return ctx;
}
