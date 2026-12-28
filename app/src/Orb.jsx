import { useEffect, useMemo, useRef } from "react";
import { sphereSvg } from "./sphereModel.js";
import { startSphere, shadesSvg } from "./sphere.js";

const escape = (s) => String(s).replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

// The website's sphere of dots between phone, relay and PC (its Connection page), with the same markup: the still
// picture from sphereModel.js and the three names. sphere.js draws the moving dots itself, into the empty paths put
// after the still dots (shadesSvg), so React only writes the picture and never draws it again; when the words change,
// the picture is written anew and started anew.
export default function Orb({ t }) {
  const ref = useRef(null);
  const html = useMemo(() => sphereSvg(true).replace("</g><g class=\"orb-way\"", `</g>${shadesSvg()}<g class="orb-way"`)
    + ["phone", "relay", "pc"].map((n) => `<span class="orb-tag orb-tag-${n}">${escape(t("orb_" + n))}</span>`).join(""), [t]);
  useEffect(() => startSphere(ref.current), [html]);
  return <div className="orb" role="img" aria-label={t("orb_label")} data-orb ref={ref} dangerouslySetInnerHTML={{ __html: html }} />;
}
