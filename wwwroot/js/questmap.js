// Lightweight pan/zoom for the quest map viewport. No external dependencies.
// Deliberately avoids setPointerCapture: capturing the pointer on the viewport
// retargets pointerup (and therefore the browser's click resolution) away from
// whatever card is under the cursor, which silently breaks click handlers on
// children. Dragging is tracked via window-level listeners instead.
//
// IMPORTANT: worldEl must be an element whose Razor-side style attribute is
// 100% static (no interpolated values). This module mutates worldEl.style.transform
// directly; if worldEl's style string is recomputed from component state (e.g. it
// also carries width/height bound to fields that change on layout rebuilds), every
// Blazor re-render that changes that string will overwrite the WHOLE style attribute
// and silently wipe out the transform this module applied, snapping the view back to
// origin. Keep sizing on a separate ancestor element and pass only the static,
// JS-owned transform target in here.
//
// Exposes:
//   initPanZoom(viewportEl, worldEl, minScale, maxScale, minimapEl, minimapViewportEl, worldWidth, worldHeight)
//   resetView(viewportEl)
//   focusOnBounds(viewportEl, worldEl, minX, minY, maxX, maxY, padding, maxScale)
//   focusOnPoint(viewportEl, worldEl, centerX, centerY, targetScale)
//   updateWorldBounds(viewportEl, worldWidth, worldHeight)
//   disposePanZoom(viewportEl)

const registry = new Map();
const DRAG_THRESHOLD = 4; // px of movement before a pointerdown counts as a drag rather than a click

export function initPanZoom(viewportEl, worldEl, minScale = 0.2, maxScale = 2, minimapEl = null, minimapViewportEl = null, worldWidth = 1, worldHeight = 1, disableAnimations = false, zoomOutputEl = null) {
    registry.get(viewportEl)?.dispose();
    const previousCursor = viewportEl.style.cursor;
    const previousTouchAction = viewportEl.style.touchAction;
    let activePointerId = null;
    let suppressTimer = null;
    let transitionTimer = null;
    let animate = !disableAnimations && !window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
    let scale = 1;
    let x = 0;
    let y = 0;
    let dragging = false;
    let moved = false;
    let startClientX = 0;
    let startClientY = 0;
    let originX = 0;
    let originY = 0;

    const apply = () => {
        worldEl.style.transform = `translate(${x}px, ${y}px) scale(${scale})`;
        if (zoomOutputEl) zoomOutputEl.textContent = Math.round(scale * 100) + '%';
        viewportEl.style.setProperty?.('--pt-map-scale', String(scale));
        if (viewportEl.dataset) viewportEl.dataset.zoom = scale < .35 ? 'overview' : scale < .7 ? 'compact' : 'detail';
        updateMinimap();
    };

    function updateMinimap() {
        if (!minimapViewportEl) return;

        const rect = viewportEl.getBoundingClientRect();
        const minimapWidth = minimapEl?.getBoundingClientRect().width || 1;
        const minimapHeight = minimapEl?.getBoundingClientRect().height || 1;
        const mmScaleX = minimapWidth / Math.max(1, worldWidth);
        const mmScaleY = minimapHeight / Math.max(1, worldHeight);

        const viewLeft = -x / scale;
        const viewTop = -y / scale;
        const viewWidth = rect.width / scale;
        const viewHeight = rect.height / scale;

        minimapViewportEl.style.left = `${viewLeft * mmScaleX}px`;
        minimapViewportEl.style.top = `${viewTop * mmScaleY}px`;
        minimapViewportEl.style.width = `${Math.max(2, viewWidth * mmScaleX)}px`;
        minimapViewportEl.style.height = `${Math.max(2, viewHeight * mmScaleY)}px`;
    }

    function suppressNextClick(e) {
        e.stopPropagation();
        e.preventDefault();
    }

    function clearTransition() {
        if (transitionTimer !== null) window.clearTimeout(transitionTimer);
        worldEl.style.transition = '';
    }

    function onPointerMove(e) {
        if (!dragging || e.pointerId !== activePointerId) return;
        const dx = e.clientX - startClientX;
        const dy = e.clientY - startClientY;
        if (!moved && Math.hypot(dx, dy) > DRAG_THRESHOLD) {
            moved = true;
            viewportEl.style.cursor = 'grabbing';
        }
        if (moved) {
            x = originX + dx;
            y = originY + dy;
            apply();
        }
    }

    function finishDrag(e, suppressClick) {
        if (!dragging || (e && e.pointerId !== activePointerId)) return;
        dragging = false;
        activePointerId = null;
        viewportEl.style.cursor = 'grab';
        window.removeEventListener('pointermove', onPointerMove);
        window.removeEventListener('pointerup', onPointerUp);
        window.removeEventListener('pointercancel', onPointerCancel);
        window.removeEventListener('blur', onBlur);
        if (moved && suppressClick && viewportEl.contains(e.target)) {
            // Only suppress this gesture's synthetic click, never a later unrelated click.
            viewportEl.addEventListener('click', suppressNextClick, { capture: true, once: true });
            suppressTimer = window.setTimeout(() => {
                viewportEl.removeEventListener('click', suppressNextClick, { capture: true });
                suppressTimer = null;
            }, 0);
        }
    }
    function onPointerUp(e) { finishDrag(e, true); }
    function onPointerCancel(e) { finishDrag(e, false); }
    function onBlur() { finishDrag(null, false); }

    function onPointerDown(e) {
        if (e.button !== 0 || e.isPrimary === false || dragging || minimapEl?.contains(e.target)) return;
        clearTransition();
        if (suppressTimer !== null) window.clearTimeout(suppressTimer);
        viewportEl.removeEventListener('click', suppressNextClick, { capture: true });
        dragging = true;
        moved = false;
        activePointerId = e.pointerId;
        startClientX = e.clientX;
        startClientY = e.clientY;
        originX = x;
        originY = y;
        window.addEventListener('pointermove', onPointerMove);
        window.addEventListener('pointerup', onPointerUp);
        window.addEventListener('pointercancel', onPointerCancel);
        window.addEventListener('blur', onBlur);
    }

    function onWheel(e) {
        clearTransition();
        e.preventDefault();

        const rect = viewportEl.getBoundingClientRect();
        const cursorX = e.clientX - rect.left;
        const cursorY = e.clientY - rect.top;

        const prevScale = scale;
        const delta = -e.deltaY * 0.0015;
        scale = Math.min(maxScale, Math.max(minScale, scale + delta * scale));

        // keep the point under the cursor stationary while zooming
        x = cursorX - ((cursorX - x) / prevScale) * scale;
        y = cursorY - ((cursorY - y) / prevScale) * scale;

        apply();
    }

    function onMinimapClick(e) {
        const rect = minimapEl.getBoundingClientRect();
        const clickX = e.clientX - rect.left;
        const clickY = e.clientY - rect.top;
        const minimapWidth = rect.width || 1;
        const minimapHeight = rect.height || 1;

        const mmScaleX = minimapWidth / Math.max(1, worldWidth);
        const mmScaleY = minimapHeight / Math.max(1, worldHeight);

        const worldX = clickX / mmScaleX;
        const worldY = clickY / mmScaleY;

        const viewportRect = viewportEl.getBoundingClientRect();
        x = viewportRect.width / 2 - worldX * scale;
        y = viewportRect.height / 2 - worldY * scale;

        apply();
    }

    function isBoundsVisible(minX, minY, maxX, maxY, padding) {
        const rect = viewportEl.getBoundingClientRect();

        // current visible region, in world coordinates
        const viewLeft = -x / scale;
        const viewTop = -y / scale;
        const viewRight = viewLeft + rect.width / scale;
        const viewBottom = viewTop + rect.height / scale;

        return (minX - padding) >= viewLeft &&
            (maxX + padding) <= viewRight &&
            (minY - padding) >= viewTop &&
            (maxY + padding) <= viewBottom;
    }

    function focusOnBounds(minX, minY, maxX, maxY, padding, maxFocusScale) {
        // if it's already comfortably in view, leave the viewport alone - this is what
        // keeps hovering across a bunch of nearby cards from constantly yanking the camera
        if (isBoundsVisible(minX, minY, maxX, maxY, padding)) return;

        const rect = viewportEl.getBoundingClientRect();
        const boundsW = Math.max(1, (maxX - minX) + padding * 2);
        const boundsH = Math.max(1, (maxY - minY) + padding * 2);

        const scaleX = rect.width / boundsW;
        const scaleY = rect.height / boundsH;
        const targetScale = Math.min(maxFocusScale, Math.max(minScale, Math.min(scaleX, scaleY, scale)));

        const centerX = (minX + maxX) / 2;
        const centerY = (minY + maxY) / 2;

        scale = targetScale;
        x = rect.width / 2 - centerX * scale;
        y = rect.height / 2 - centerY * scale;

        clearTransition();
        if (animate) worldEl.style.transition = 'transform 0.25s ease-out';
        apply();
        transitionTimer = window.setTimeout(() => { worldEl.style.transition = ''; }, 260);
    }

    function focusOnPoint(centerX, centerY, targetScale) {
        const rect = viewportEl.getBoundingClientRect();

        scale = Math.min(maxScale, Math.max(minScale, targetScale));
        x = rect.width / 2 - centerX * scale;
        y = rect.height / 2 - centerY * scale;

        clearTransition();
        if (animate) worldEl.style.transition = 'transform 0.3s ease-out';
        apply();
        transitionTimer = window.setTimeout(() => { worldEl.style.transition = ''; }, 320);
    }

    function onKeyDown(e) {
        if (e.target !== viewportEl || e.ctrlKey || e.metaKey || e.altKey) return;
        const directions = { ArrowLeft: [100, 0], ArrowRight: [-100, 0], ArrowUp: [0, 100], ArrowDown: [0, -100] };
        if (!directions[e.key]) return;
        e.preventDefault();
        clearTransition();
        x += directions[e.key][0]; y += directions[e.key][1]; apply();
    }
    const resize = () => {
        const rect = viewportEl.getBoundingClientRect();
        if (lastWidth > 0 && lastHeight > 0 && rect.width > 0 && rect.height > 0) {
            x += (rect.width - lastWidth) / 2; y += (rect.height - lastHeight) / 2;
        }
        if (rect.width > 0 && rect.height > 0) { lastWidth = rect.width; lastHeight = rect.height; }
        apply();
    };
    let lastWidth = viewportEl.getBoundingClientRect().width;
    let lastHeight = viewportEl.getBoundingClientRect().height;
    viewportEl.style.cursor = 'grab';
    viewportEl.style.touchAction = 'none';

    viewportEl.addEventListener('pointerdown', onPointerDown);
    viewportEl.addEventListener('wheel', onWheel, { passive: false });
    viewportEl.addEventListener('keydown', onKeyDown);

    if (minimapEl) {
        minimapEl.style.cursor = 'pointer';
        minimapEl.addEventListener('click', onMinimapClick);
    }

    const resizeObserver = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(resize) : null;
    resizeObserver?.observe(viewportEl);
    if (minimapEl) resizeObserver?.observe(minimapEl);
    apply();

    registry.set(viewportEl, {
        reset() {
            scale = 1;
            x = 0;
            y = 0;
            apply();
        },
        focusOnBounds,
        focusOnPoint,
        setReducedMotion(disabled) {
            animate = !disabled && !window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
            if (!animate) clearTransition();
        },
        zoom(factor) {
            clearTransition();
            const rect = viewportEl.getBoundingClientRect();
            const previous = scale;
            scale = Math.min(maxScale, Math.max(minScale, scale * factor));
            x = rect.width / 2 - ((rect.width / 2 - x) / previous) * scale;
            y = rect.height / 2 - ((rect.height / 2 - y) / previous) * scale;
            apply();
        },
        fit(padding, minimum = minScale) {
            clearTransition();
            const rect = viewportEl.getBoundingClientRect();
            scale = Math.min(1, maxScale, Math.max(minimum, minScale, Math.min(Math.max(1, rect.width - padding * 2) / Math.max(1, worldWidth), Math.max(1, rect.height - padding * 2) / Math.max(1, worldHeight))));
            x = (rect.width - worldWidth * scale) / 2;
            y = (rect.height - worldHeight * scale) / 2;
            apply();
        },
        updateWorldBounds(newWidth, newHeight) {
            worldWidth = newWidth;
            worldHeight = newHeight;
            updateMinimap();
        },
        dispose() {
            finishDrag(null, false);
            resizeObserver?.disconnect();
            clearTransition();
            if (suppressTimer !== null) window.clearTimeout(suppressTimer);
            viewportEl.style.cursor = previousCursor;
            viewportEl.style.touchAction = previousTouchAction;
            viewportEl.removeEventListener('pointerdown', onPointerDown);
            viewportEl.removeEventListener('wheel', onWheel);
            viewportEl.removeEventListener('keydown', onKeyDown);
            minimapEl?.removeEventListener('click', onMinimapClick);
            window.removeEventListener('pointermove', onPointerMove);
            window.removeEventListener('pointerup', onPointerUp);
            viewportEl.removeEventListener('click', suppressNextClick, { capture: true });
            registry.delete(viewportEl);
        }
    });
}

export function resetView(viewportEl) {
    registry.get(viewportEl)?.reset();
}

export function focusOnBounds(viewportEl, worldEl, minX, minY, maxX, maxY, padding = 100, maxScale = 1.3) {
    registry.get(viewportEl)?.focusOnBounds(minX, minY, maxX, maxY, padding, maxScale);
}

// Always moves (no "already visible" skip) - used for deliberate, explicit navigation
// like search results or the quest-detail prev/next chips, as opposed to hover.
export function focusOnPoint(viewportEl, worldEl, centerX, centerY, targetScale = 1.0) {
    registry.get(viewportEl)?.focusOnPoint(centerX, centerY, targetScale);
}

// Called whenever the layout is rebuilt (filter toggle, profile switch, etc.) so the
// minimap's scale factors stay accurate against the new world size.
export function updateWorldBounds(viewportEl, worldWidth, worldHeight) {
    registry.get(viewportEl)?.updateWorldBounds(worldWidth, worldHeight);
}

export function disposePanZoom(viewportEl) {
    registry.get(viewportEl)?.dispose();
}
export function zoomBy(viewportEl, factor) { registry.get(viewportEl)?.zoom(factor); }
export function fitView(viewportEl, padding = 40, minimum = 0) { registry.get(viewportEl)?.fit(padding, minimum); }
export function setReducedMotion(viewportEl, disabled) { registry.get(viewportEl)?.setReducedMotion(disabled); }

export function focusViewport(viewportEl) { viewportEl?.focus({ preventScroll: true }); }
