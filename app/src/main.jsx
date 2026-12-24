import React, { useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import App from "./App.jsx";
import Live from "./Live.jsx";
import DotField from "./DotField.jsx";
import "./style.css";

// "#demo" shows the design preview with sample data; everything else is the real app.
function Root() {
  const [demo, setDemo] = useState(() => location.hash === "#demo");
  useEffect(() => {
    const on = () => setDemo(location.hash === "#demo");
    addEventListener("hashchange", on);
    return () => removeEventListener("hashchange", on);
  }, []);
  return <>{<DotField />}{demo ? <App /> : <Live />}</>;
}

createRoot(document.getElementById("root")).render(<Root />);