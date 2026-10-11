import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router';

export function useLeaveGuard(when: boolean) {
  const navigate = useNavigate();
  const [pendingTo, setPendingTo] = useState<string | null>(null);
  const allowLeave = useRef(false);

  useEffect(() => {
    if (!when) {
      return undefined;
    }
    allowLeave.current = false;
    const onBeforeUnload = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      event.returnValue = '';
    };
    const onClick = (event: MouseEvent) => {
      if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
        return;
      }
      const target = event.target;
      if (!(target instanceof Element)) {
        return;
      }
      const anchor = target.closest('a');
      if (!(anchor instanceof HTMLAnchorElement) || anchor.target === '_blank' || anchor.hasAttribute('download')) {
        return;
      }
      const href = anchor.getAttribute('href');
      if (!href || href.startsWith('#')) {
        return;
      }
      const url = new URL(anchor.href, window.location.href);
      if (url.origin !== window.location.origin) {
        return;
      }
      event.preventDefault();
      event.stopPropagation();
      setPendingTo(`${url.pathname}${url.search}${url.hash}`);
    };
    window.history.pushState({ lithographGuard: true }, '', window.location.href);
    const onPop = () => {
      if (allowLeave.current) {
        return;
      }
      window.history.pushState({ lithographGuard: true }, '', window.location.href);
      setPendingTo('__back__');
    };
    window.addEventListener('beforeunload', onBeforeUnload);
    document.addEventListener('click', onClick, true);
    window.addEventListener('popstate', onPop);
    return () => {
      window.removeEventListener('beforeunload', onBeforeUnload);
      document.removeEventListener('click', onClick, true);
      window.removeEventListener('popstate', onPop);
    };
  }, [when]);

  function stay() {
    setPendingTo(null);
  }

  function leave() {
    const target = pendingTo;
    setPendingTo(null);
    if (!target) {
      return;
    }
    allowLeave.current = true;
    if (target === '__back__') {
      window.history.go(-2);
      return;
    }
    navigate(target);
  }

  return { pendingTo, stay, leave };
}
