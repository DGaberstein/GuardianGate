// Wraps an async function so a second call while the first is on its way is ignored (returns null).
// `run.pending` tells whether a call is on its way, so buttons can be switched off.
export function once(fn) {
  let pending = false;
  const run = async (...args) => {
    if (pending) return null;
    pending = true;
    try {
      return await fn(...args);
    } finally {
      pending = false;
    }
  };
  Object.defineProperty(run, "pending", { get: () => pending });
  return run;
}
