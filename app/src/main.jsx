import React, { useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import App from "./App.jsx";
import Live, { PcApp, PhonePreview, PairPreview } from "./Live.jsx";
import { inPc } from "./pcBridge.js";
import { startPointerGlow } from "./pointerGlow.js";
import "./style.css";

// The demo inside the program on the PC, for its picture: the page as a browser shows it. The program's page
// comes with the "pc" class on its body, which lays out the settings window; it goes.
function DemoPreview() {
  useEffect(() => { document.body.classList.remove("pc"); }, []);
  return <App />;
}

// "#demo" shows the design preview with sample data; everything else is the real app.
function Root() {
  const [demo, setDemo] = useState(() => location.hash === "#demo");
  useEffect(() => {
    const on = () => setDemo(location.hash === "#demo");
    addEventListener("hashchange", on);
    return () => removeEventListener("hashchange", on);
  }, []);
  // Inside the GuardianGate program on the PC: the settings window. Three more pages are there for the preview
  // and the pictures: "#phone" is the phone layout fed by the program (the preview's "Phone app" window),
  // "#phone-pair" the phone app before it is paired, and "#demo" the demo.
  if (inPc()) {
    if (location.hash === "#phone") return <PhonePreview />;
    if (location.hash === "#phone-pair") return <PairPreview />;
    return demo ? <DemoPreview /> : <PcApp />;
  }
  return demo ? <App /> : <Live />;
}

// the purple dots of the page follow the mouse
startPointerGlow();
createRoot(document.getElementById("root")).render(<Root />);
