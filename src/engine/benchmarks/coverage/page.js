// Without this script every value is still on the page: the history has a table and each gap is a link.
for (const figure of document.querySelectorAll("figure")) {
  const cross = figure.querySelector(".cross");
  const tip = document.createElement("div");
  tip.className = "tip";
  tip.hidden = true;
  figure.append(tip);
  const line = (text, kind) => {
    const row = document.createElement("div");
    if (kind) row.append(Object.assign(document.createElement("i"), { className: "key " + kind }));
    row.append(text);
    tip.append(row);
  };
  for (const hit of figure.querySelectorAll(".hit")) {
    hit.addEventListener("pointerenter", () => {
      tip.replaceChildren();
      line(hit.dataset.title);
      for (const row of hit.dataset.rows.split("|")) {
        const [kind, value, name] = row.split(";");
        line(value + " " + name, kind);
      }
      line(hit.dataset.foot);
      cross.setAttribute("x1", hit.dataset.x);
      cross.setAttribute("x2", hit.dataset.x);
      cross.style.visibility = "visible";
      tip.hidden = false;
      const box = figure.getBoundingClientRect(), at = hit.getBoundingClientRect();
      const middle = at.left + at.width / 2 - box.left;
      tip.style.left = Math.max(0, middle > box.width / 2 ? middle - tip.offsetWidth - 12 : middle + 12) + "px";
      tip.style.top = at.top - box.top + 8 + "px";
    });
  }
  figure.querySelector("svg").addEventListener("pointerleave", () => {
    tip.hidden = true;
    cross.style.visibility = "hidden";
  });
}

const gaps = [...document.querySelectorAll("tr[data-gap]")];
function jump(step) {
  if (gaps.length === 0) return;
  const now = gaps.findIndex(row => "#" + row.id === location.hash);
  const next = now < 0 ? (step > 0 ? 0 : gaps.length - 1) : (now + step + gaps.length) % gaps.length;
  location.hash = gaps[next].id;
}
for (const button of document.querySelectorAll("button[data-step]")) button.addEventListener("click", () => jump(Number(button.dataset.step)));
addEventListener("keydown", event => {
  if (event.ctrlKey || event.metaKey || event.altKey) return;
  if (event.key === "n") jump(1);
  if (event.key === "p") jump(-1);
});
