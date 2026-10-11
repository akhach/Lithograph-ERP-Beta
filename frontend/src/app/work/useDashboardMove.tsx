import { useRef, useState, type ReactNode } from 'react';
import { MoveMenu } from './DashboardMove';
import {
  canMoveRecord,
  commitDashboardMove,
  pickerDeadline,
  pickerDraft,
  pickerError,
  planMove,
  type MoveClock,
  type MoveMode,
  type MoveRequest,
  type PickerDraft,
} from './movePlan';
import type { OrderDetail, OrderListItem, OrderMoveRequest, OrderMoveResult } from './workClient';

export type DashboardMoveControls = {
  draggingId: string | null;
  draggingColumn: string | null;
  pendingId: string | null;
  dragLocked: boolean;
  onDragStart: (order: OrderListItem, columnId: string) => void;
  onDragEnd: () => void;
  onDrop: (columnId: string) => void;
  moveControl: (order: OrderListItem, columnId: string) => ReactNode;
};

type OpenPicker = {
  order: OrderListItem;
  mode: MoveMode;
  target: string;
  draft: PickerDraft;
  message: string | null;
};

type PendingCheck = {
  order: OrderListItem;
  request: MoveRequest;
};

type UseDashboardMoveInput = {
  enabled: boolean;
  mode: MoveMode;
  clock: MoveClock | null;
  moveOrder?: (orderId: string, request: OrderMoveRequest) => Promise<OrderMoveResult>;
  getOrder?: (orderId: string) => Promise<OrderDetail>;
  setHeld: (held: boolean) => void;
  onRefresh: () => void;
};

export function useDashboardMove({
  enabled,
  mode,
  clock,
  moveOrder,
  getOrder,
  setHeld,
  onRefresh,
}: UseDashboardMoveInput) {
  const [draggingId, setDraggingId] = useState<string | null>(null);
  const [draggingColumn, setDraggingColumn] = useState<string | null>(null);
  const [pendingId, setPendingId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [picker, setPicker] = useState<OpenPicker | null>(null);
  const [check, setCheck] = useState<PendingCheck | null>(null);
  const dragRef = useRef<{ order: OrderListItem; columnId: string } | null>(null);
  const dragHeld = useRef(false);
  const pickerRef = useRef<OpenPicker | null>(null);
  const pendingRef = useRef<string | null>(null);
  pickerRef.current = picker;
  pendingRef.current = pendingId;

  function showNotice(message: string) {
    setNotice(message);
    setError(null);
  }

  function showError(message: string) {
    setError(message);
    setNotice(null);
  }

  function releaseDrag() {
    const held = dragHeld.current;
    dragHeld.current = false;
    dragRef.current = null;
    setDraggingId(null);
    setDraggingColumn(null);
    if (held) {
      setHeld(false);
    }
  }

  function begin(order: OrderListItem, columnId: string, target: string, moveMode: MoveMode = mode) {
    if (!enabled || !clock || !moveOrder || !getOrder || pickerRef.current || pendingRef.current) {
      return;
    }
    const plan = planMove({ mode: moveMode, target, sourceColumn: columnId, order, clock });
    if (plan.kind === 'noop') {
      showNotice('Already in this group.');
      return;
    }
    if (plan.kind === 'invalid') {
      showError(plan.message);
      return;
    }
    if (plan.kind === 'picker') {
      setNotice(null);
      setError(null);
      setCheck(null);
      setHeld(true);
      const nextPicker = {
        order,
        mode: moveMode,
        target,
        draft: pickerDraft(target, order.deadline, clock),
        message: null,
      };
      pickerRef.current = nextPicker;
      setPicker(nextPicker);
      return;
    }
    void run(order, { version: order.version, mode: moveMode, target, deadline: plan.deadline }, false);
  }

  async function run(order: OrderListItem, request: MoveRequest, fromPicker: boolean, checkOnly = false) {
    if (!clock || !moveOrder || !getOrder) {
      return;
    }
    setHeld(true);
    setPendingId(order.id);
    pendingRef.current = order.id;
    setCheck(null);
    showNotice(checkOnly ? `Checking ${order.title}…` : `Moving ${order.title}…`);
    try {
      const outcome = await commitDashboardMove({
        move: moveOrder,
        read: async (orderId) => {
          const saved = await getOrder(orderId);
          return {
            deadline: saved.deadline,
            isUrgent: saved.isUrgent,
            workState: saved.workState,
            version: saved.version,
          };
        },
        orderId: order.id,
        title: order.title,
        before: {
          deadline: order.deadline,
          isUrgent: order.isUrgent,
          workState: order.derivedStatus,
          version: order.version,
        },
        request,
        clock,
        checkOnly,
      });
      if (outcome.keepPicker && fromPicker) {
        setPicker((current) => current ? { ...current, message: outcome.message } : current);
        setNotice(null);
        setError(null);
        return;
      }
      if (fromPicker) {
        setPicker(null);
        pickerRef.current = null;
        setHeld(false);
      }
      if (outcome.outcome === 'unconfirmed') {
        setCheck({ order, request });
        showError(outcome.message);
        onRefresh();
        return;
      }
      if (outcome.outcome === 'conflict') {
        showError(outcome.message);
        onRefresh();
        return;
      }
      if (outcome.outcome === 'rejected') {
        showError(outcome.message);
        return;
      }
      if (outcome.outcome === 'saved') {
        showNotice(outcome.message);
        onRefresh();
        return;
      }
      showNotice(outcome.message);
    } catch {
      if (fromPicker) {
        setPicker(null);
        pickerRef.current = null;
        setHeld(false);
      }
      setCheck({ order, request });
      showError('The move could not be confirmed. It was not reported as saved.');
      onRefresh();
    } finally {
      pendingRef.current = null;
      setPendingId(null);
      setHeld(false);
    }
  }

  function onDragStart(order: OrderListItem, columnId: string) {
    if (!enabled || pickerRef.current || pendingRef.current) {
      return;
    }
    dragRef.current = { order, columnId };
    if (!dragHeld.current) {
      dragHeld.current = true;
      setHeld(true);
    }
    setDraggingId(order.id);
    setDraggingColumn(columnId);
  }

  const controls: DashboardMoveControls | null = enabled ? {
    draggingId,
    draggingColumn,
    pendingId,
    dragLocked: picker !== null || pendingId !== null,
    onDragStart,
    onDragEnd: releaseDrag,
    onDrop: (columnId) => {
      const drag = dragRef.current;
      if (drag) {
        begin(drag.order, drag.columnId, columnId);
      }
      releaseDrag();
    },
    moveControl: (order, columnId) => canMoveRecord(order) ? (
      <MoveMenu
        order={order}
        columnId={columnId}
        mode={mode}
        disabled={pendingId === order.id}
        onChoose={(target) => begin(order, columnId, target)}
      />
    ) : null,
  } : null;

  return {
    controls,
    notice,
    error,
    canCheck: check !== null,
    check: () => {
      if (check) {
        void run(check.order, check.request, false, true);
      }
    },
    picker: picker ? {
      title: picker.order.title,
      target: picker.target,
      draft: picker.draft,
      message: picker.message,
      busy: pendingId === picker.order.id,
    } : null,
    cancelPicker: () => {
      if (pendingRef.current) {
        return;
      }
      setPicker(null);
      pickerRef.current = null;
      setHeld(false);
    },
    changeDraft: (patch: Partial<PickerDraft>) => {
      setPicker((current) => current ? { ...current, draft: { ...current.draft, ...patch }, message: null } : current);
    },
    confirmPicker: () => {
      if (!picker || !clock || pendingRef.current) {
        return;
      }
      const message = pickerError(picker.target, picker.draft.date, picker.draft.time, clock, picker.order.deadline);
      if (message) {
        setPicker({ ...picker, message });
        return;
      }
      void run(
        picker.order,
        {
          version: picker.order.version,
          mode: picker.mode,
          target: picker.target,
          deadline: pickerDeadline(picker.draft.date, picker.draft.time, clock.timeZone),
        },
        true,
      );
    },
  };
}
