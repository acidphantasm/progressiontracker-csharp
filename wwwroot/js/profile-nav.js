const observers = new WeakMap();

export function observe(nav) {
    dispose(nav);
    const tabs = nav.querySelector('.pt-profile-tabs');
    if (!tabs) return;
    const measure = () => {
        nav.dataset.overflow = String(!tabs.children.length || tabs.scrollWidth > nav.clientWidth);
    };
    const observer = new ResizeObserver(measure);
    observer.observe(nav);
    observer.observe(tabs);
    observers.set(nav, observer);
    measure();
}

export function dispose(nav) {
    observers.get(nav)?.disconnect();
    observers.delete(nav);
}
