import { useEffect, useState, type ReactNode } from 'react';
import Alert from '@mui/material/Alert';
import { ServiceInterrupted } from './availability';

type Notice = 'interrupted' | 'restored' | null;

export function AvailabilityNotice({ children }: { children: ReactNode }) {
  const [notice, setNotice] = useState<Notice>(null);

  useEffect(() => {
    let stopped = false;
    let timer: number;
    const controller = new AbortController();
    async function check() {
      let ready = false;
      try {
        const response = await fetch('/health/ready', {
          credentials: 'omit', cache: 'no-store', redirect: 'error',
          signal: AbortSignal.any([controller.signal, AbortSignal.timeout(5000)]),
        });
        ready = response.status === 200 && await response.text() === 'ready';
      } catch {
        // A timeout or transport error cannot establish availability.
      }
      if (stopped) return;
      setNotice(previous => !ready ? 'interrupted' : previous === 'interrupted' ? 'restored' : previous);
      timer = window.setTimeout(check, ready ? 15000 : 5000);
    }
    void check();
    return () => {
      stopped = true;
      controller.abort();
      window.clearTimeout(timer);
    };
  }, []);

  return (
    <ServiceInterrupted value={notice === 'interrupted'}>
      {notice === 'interrupted' && (
        <Alert severity="warning">
          Service availability can’t be confirmed. Keep this page open and wait before saving. A pending save may still complete.
        </Alert>
      )}
      {notice === 'restored' && (
        <Alert severity="info" onClose={() => setNotice(null)}>
          Service is available again. This does not confirm any save. Follow the recovery instructions on your form.
        </Alert>
      )}
      {children}
    </ServiceInterrupted>
  );
}
