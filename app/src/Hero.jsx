import Dots, { Bar, barDots, dotTime } from "./Dots.jsx";

const BAR = 24;

// The top of the Today page, laid out as the website's time panel: the label, the time left in big dots, a bar
// of dots, one line of text and three small figures. The lit dots of the bar are the time that is left (a day
// without a limit, limit 0, is full); with little time left (low) they are purple.
export default function Hero({ pill, left, limit, caption, label, stats, low }) {
  const lit = limit > 0 ? barDots(Math.min(1, left / limit), BAR) : BAR;
  return (
    <section className="panel screen">
      <p className="lbl">{pill}</p>
      <Dots text={dotTime(left)} label={label} className="big" />
      <Bar lit={lit} count={BAR} back={low} />
      <p className="hero-line">{caption}</p>
      <div className="stats">
        {stats.map((s) => (
          <div key={s.label}><b>{s.value}</b><small>{s.label}</small></div>
        ))}
      </div>
    </section>
  );
}
