globalThis.doorjam = {
    address: () => location.origin + location.pathname,
    query: () => decodeURIComponent(location.search + location.hash)
};
