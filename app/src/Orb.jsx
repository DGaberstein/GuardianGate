import { useEffect, useMemo, useRef } from "react";
import { sphereSvg } from "./sphereModel.js";
import { startSphere } from "./sphere.js";

const escape = (s) => String(s).replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

// The website's sphere of dots between phone, relay and PC (its Connection page), with the same markup: the still
// picture from sphereModel.js and the three names. sphere.js moves the dots itself, so React only writes the picture
// and never draws its circles again; when the words change, the picture is written anew and started anew.
export default function Orb({ t }) {
  const ref = useRef(null);
  const html = useMemo(() => sphereSvg(true)
    + ["phone", "relay", "pc"].map((n) => `<span class="orb-tag orb-tag-${n}">${escape(t("orb_" + n))}</span>`).join(""), [t]);
  useEffect(() => startSphere(ref.current), [html]);
  return <div className="orb" role="img" aria-label={t("orb_label")} data-orb ref={ref} dangerouslySetInnerHTML={{ __html: html }} />;
}
