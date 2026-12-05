import { createContext, useContext } from 'react';

/** What the dialog says. "danger" turns the main button red for actions that are hard to undo. */
export interface ConfirmOptions {
  title: string;
  description?: string;
  confirmLabel?: string;
  cancelLabel?: string;
  tone?: 'normal' | 'danger';
}

/** A dialog that also asks for a short text, e.g. the reason for rejecting an ID. */
export interface AskOptions extends ConfirmOptions {
  inputLabel: string;
  placeholder?: string;
  defaultValue?: string;
  /** The main button stays disabled until something is typed. */
  required?: boolean;
}

export interface ConfirmApi {
  /** Resolves true when the person presses the main button, false when they cancel or close it. */
  confirm: (options: ConfirmOptions) => Promise<boolean>;
  /** Resolves with the typed text (trimmed), or null when they cancel. */
  ask: (options: AskOptions) => Promise<string | null>;
}

/**
 * Branded replacement for the browser's confirm() and prompt() boxes.
 * Usage: const { confirm } = useConfirm(); if (!(await confirm({ title: 'Cancel booking?' }))) return;
 */
export const ConfirmContext = createContext<ConfirmApi>({
  confirm: async () => false,
  ask: async () => null,
});

export const useConfirm = () => useContext(ConfirmContext);
