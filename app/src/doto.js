// Doto page names in the PC settings window. The build marks the page with the class "doto" only when the Doto
// font file came with the program (installer/build-webui.ps1), so without the file the titles stay drawn in dots.
// The phone writes its titles in plain letters; what the child sees never depends on a font file.

export function hasDoto(doc = globalThis.document) {
  return !!doc?.documentElement?.classList?.contains("doto");
}

// "plain" on the phone, "font" in the settings window with Doto, "dots" in the settings window without it.
export function titleLook({ pc, doto }) {
  if (!pc) return "plain";
  return doto ? "font" : "dots";
}
