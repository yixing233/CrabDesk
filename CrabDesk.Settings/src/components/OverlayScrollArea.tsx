import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type CSSProperties,
  type PointerEvent as ReactPointerEvent,
  type ReactNode,
} from "react";

const MIN_THUMB_HEIGHT = 28;
const HIDE_DELAY_MS = 900;

interface ThumbGeometry {
  top: number;
  height: number;
}

interface DragState {
  pointerId: number;
  startY: number;
  startScrollTop: number;
}

/**
 * Scroll container with a floating thumb instead of the native scrollbar:
 * the scrollbar never reserves width, has no track and no arrow buttons, and
 * fades out when idle.
 */
export function OverlayScrollArea({
  className,
  viewClassName,
  ariaLabel,
  role,
  viewRef: externalViewRef,
  children,
}: {
  className?: string;
  viewClassName?: string;
  ariaLabel?: string;
  role?: string;
  viewRef?: { current: HTMLDivElement | null };
  children: ReactNode;
}) {
  const viewRef = useRef<HTMLDivElement | null>(null);
  const hideTimerRef = useRef<number | null>(null);
  const dragRef = useRef<DragState | null>(null);
  const [geometry, setGeometry] = useState<ThumbGeometry | null>(null);
  const [visible, setVisible] = useState(false);
  const [dragging, setDragging] = useState(false);

  const clearHideTimer = useCallback(() => {
    if (hideTimerRef.current !== null) {
      window.clearTimeout(hideTimerRef.current);
      hideTimerRef.current = null;
    }
  }, []);

  const revealThumb = useCallback(() => {
    clearHideTimer();
    setVisible(true);
  }, [clearHideTimer]);

  const scheduleHide = useCallback(() => {
    clearHideTimer();
    hideTimerRef.current = window.setTimeout(() => {
      hideTimerRef.current = null;
      if (dragRef.current === null) {
        setVisible(false);
      }
    }, HIDE_DELAY_MS);
  }, [clearHideTimer]);

  /** Reads layout and only commits a new position when it actually changed. */
  const syncThumb = useCallback(() => {
    const view = viewRef.current;
    if (!view) {
      return;
    }

    const { scrollTop, scrollHeight, clientHeight } = view;
    if (clientHeight <= 0 || scrollHeight <= clientHeight + 1) {
      setGeometry((current) => (current === null ? current : null));
      return;
    }

    const height = Math.max(MIN_THUMB_HEIGHT, (clientHeight / scrollHeight) * clientHeight);
    const maxTop = clientHeight - height;
    const scrollable = scrollHeight - clientHeight;
    const top = scrollable > 0 ? (scrollTop / scrollable) * maxTop : 0;

    setGeometry((current) => {
      if (
        current !== null &&
        Math.abs(current.top - top) < 0.5 &&
        Math.abs(current.height - height) < 0.5
      ) {
        return current;
      }

      return { top, height };
    });
  }, []);

  // Content height changes without a scroll event (page switch, async data),
  // so re-measure after every commit. State is only written when it differs.
  useEffect(() => {
    syncThumb();
  });

  useEffect(() => {
    const view = viewRef.current;
    if (!view || typeof ResizeObserver === "undefined") {
      return;
    }

    const observer = new ResizeObserver(() => syncThumb());
    observer.observe(view);
    return () => observer.disconnect();
  }, [syncThumb]);

  useEffect(() => clearHideTimer, [clearHideTimer]);

  const handleScroll = useCallback(() => {
    syncThumb();
    revealThumb();
    scheduleHide();
  }, [revealThumb, scheduleHide, syncThumb]);

  const handlePointerEnter = useCallback(() => {
    revealThumb();
    clearHideTimer();
  }, [clearHideTimer, revealThumb]);

  const handlePointerLeave = useCallback(() => {
    if (dragRef.current === null) {
      scheduleHide();
    }
  }, [scheduleHide]);

  const handleThumbPointerDown = useCallback(
    (event: ReactPointerEvent<HTMLDivElement>) => {
      const view = viewRef.current;
      if (!view) {
        return;
      }

      event.preventDefault();
      event.currentTarget.setPointerCapture(event.pointerId);
      dragRef.current = {
        pointerId: event.pointerId,
        startY: event.clientY,
        startScrollTop: view.scrollTop,
      };
      setDragging(true);
      revealThumb();
      clearHideTimer();
    },
    [clearHideTimer, revealThumb],
  );

  const handleThumbPointerMove = useCallback((event: ReactPointerEvent<HTMLDivElement>) => {
    const drag = dragRef.current;
    const view = viewRef.current;
    if (!drag || !view || event.pointerId !== drag.pointerId) {
      return;
    }

    const scrollable = view.scrollHeight - view.clientHeight;
    if (scrollable <= 0) {
      return;
    }

    const thumbTrack = Math.max(1, view.clientHeight - (geometry?.height ?? 0));
    view.scrollTop = drag.startScrollTop + ((event.clientY - drag.startY) * scrollable) / thumbTrack;
  }, [geometry?.height]);

  const handleThumbPointerUp = useCallback(
    (event: ReactPointerEvent<HTMLDivElement>) => {
      if (dragRef.current?.pointerId !== event.pointerId) {
        return;
      }

      dragRef.current = null;
      setDragging(false);
      if (event.currentTarget.hasPointerCapture(event.pointerId)) {
        event.currentTarget.releasePointerCapture(event.pointerId);
      }

      scheduleHide();
    },
    [scheduleHide],
  );

  const thumbStyle: CSSProperties | undefined = geometry
    ? { top: `${geometry.top}px`, height: `${geometry.height}px` }
    : undefined;
  const hasOverflow = geometry !== null;

  return (
    <div
      className={className ? `overlay-scroll ${className}` : "overlay-scroll"}
      data-scrollable={hasOverflow}
      data-visible={hasOverflow && visible}
      onPointerEnter={handlePointerEnter}
      onPointerLeave={handlePointerLeave}
    >
      <div
        ref={(node) => {
          viewRef.current = node;
          if (externalViewRef) {
            externalViewRef.current = node;
          }
        }}
        className={viewClassName ? `overlay-scroll-view ${viewClassName}` : "overlay-scroll-view"}
        tabIndex={0}
        role={role ?? (ariaLabel ? "region" : undefined)}
        aria-label={ariaLabel}
        onScroll={handleScroll}
      >
        {children}
      </div>
      {hasOverflow ? (
        <div
          className={dragging ? "overlay-scroll-thumb is-dragging" : "overlay-scroll-thumb"}
          style={thumbStyle}
          onPointerDown={handleThumbPointerDown}
          onPointerMove={handleThumbPointerMove}
          onPointerUp={handleThumbPointerUp}
          onPointerCancel={handleThumbPointerUp}
        />
      ) : null}
    </div>
  );
}
