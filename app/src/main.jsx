import React, { useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import App from "./App.jsx";
import Live, { PcApp, PhonePreview } from "./Live.jsx";
import { inPc } from "./pcBridge.js";
import { startPointerGlow } from "./pointerGlow.js";
import "./style.css";

// "#demo" shows the design preview with sample data; everything else is the real app.
function Root() {
  const [demo, setDemo] = useState(() => location.hash === "#demo");
  useEffect(() => {
    const on = () => setDemo(location.hash === "#demo");
    addEventListener("hashchange", on);
    return () => removeEventListener("hashchange", on);
  }, []);
  // inside the GuardianGate program on the PC: the settings window; "#phone" is the phone layout fed by the
  // program (the preview's "Phone app" window and its pictures)
  if (inPc()) return location.hash === "#phone" ? <PhonePreview /> : <PcApp />;
  return demo ? <App /> : <Live />;
}

// the purple dots of the page follow the mouse
startPointerGlow();
createRoot(document.getElementById("root")).render(<Root />);
