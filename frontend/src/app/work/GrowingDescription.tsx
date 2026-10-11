import { useLayoutEffect, useRef } from 'react';
import Box from '@mui/material/Box';
import { tokens } from '../../theme/tokens';

export function GrowingDescription({
  value,
  readOnly,
  onChange,
}: {
  value: string;
  readOnly: boolean;
  onChange: (value: string) => void;
}) {
  const ref = useRef<HTMLTextAreaElement>(null);
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) {
      return undefined;
    }
    const grow = () => {
      node.style.height = '0px';
      let next = node.scrollHeight;
      node.style.height = `${next}px`;
      for (let attempt = 0; attempt < 4 && node.scrollHeight > node.clientHeight; attempt += 1) {
        next += node.scrollHeight - node.clientHeight;
        node.style.height = `${next}px`;
      }
    };
    grow();
    if (typeof ResizeObserver === 'undefined') {
      return undefined;
    }
    let width = node.clientWidth;
    const observer = new ResizeObserver(() => {
      if (node.clientWidth === width) {
        return;
      }
      width = node.clientWidth;
      grow();
    });
    observer.observe(node.parentElement ?? node);
    return () => observer.disconnect();
  }, [value]);

  return (
    <Box
      component="textarea"
      ref={ref}
      aria-label="Description"
      readOnly={readOnly}
      value={value}
      rows={1}
      onChange={(event) => onChange(event.target.value)}
      style={{ resize: 'none', overflow: 'hidden' }}
      sx={{
        width: '100%',
        boxSizing: 'border-box',
        minHeight: 72,
        p: 1,
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
        bgcolor: 'background.paper',
        color: 'text.primary',
        font: 'inherit',
        fontSize: tokens.size.body,
        lineHeight: 1.4,
      }}
    />
  );
}
