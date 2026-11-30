import { useEffect, useState } from "react";
import { travelService } from "@morwalpizvideo/services";
import type { TravelMatch } from "@morwalpizvideo/models";

export default function Rides() {
  const [matches, setMatches] = useState<TravelMatch[]>([]);
  useEffect(() => { void travelService.matches().then(data => setMatches(data as TravelMatch[])); }, []);
  return (
    <div className="booking-page">
      <header className="booking-page-header"><p className="booking-kicker">Transportation</p><h1>Find fellow attendees</h1></header>
      {matches.length === 0 ? <section className="booking-empty"><h2>No matches yet</h2><p>Create a match or choose one after the range is added.</p></section> :
        <div className="booking-list">{matches.map(match => <article key={match.id}><h2>{match.name}</h2><p>{match.startDate} – {match.endDate}</p></article>)}</div>}
    </div>
  );
}
