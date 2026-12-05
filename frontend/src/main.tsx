import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router';
import './index.css';
import App from './App.tsx';
import { AuthProvider } from './AuthProvider.tsx';
import { ToastProvider } from './ToastProvider.tsx';
import { ConfirmProvider } from './components/ConfirmDialog.tsx';

// Offline support + installability. Only in the built (production) app: during development a service
// worker would keep serving old files, which is confusing.
if ('serviceWorker' in navigator && import.meta.env.PROD) {
  window.addEventListener('load', () => { navigator.serviceWorker.register('/sw.js').catch(() => {}); });
}

// BrowserRouter keeps the page in sync with the address bar, so Back, refresh and links work.
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <AuthProvider>
        <ToastProvider>
          <ConfirmProvider>
            <App />
          </ConfirmProvider>
        </ToastProvider>
      </AuthProvider>
    </BrowserRouter>
  </StrictMode>,
);
