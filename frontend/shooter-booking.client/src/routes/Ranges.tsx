import { useEffect, useState } from "react";
import { travelService } from "@morwalpizvideo/services";
import type { TravelRange } from "@morwalpizvideo/models";

export default function Ranges() {
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<TravelRange[]>([]);
  useEffect(() => { void travelService.ranges(query).then(data => setItems(data as TravelRange[])); }, [query]);
  return (
    <div className="booking-page">
      <header className="booking-page-header"><p className="booking-kicker">Ranges</p><h1>Range knowledge</h1></header>
      <label className="booking-search">Search ranges<input value={query} onChange={event => setQuery(event.target.value)} placeholder="Range or town" /></label>
      {items.length === 0 ? <section className="booking-empty"><h2>No ranges yet</h2><p>Add the first range and share what shooters should know.</p></section> :
        <div className="booking-list">{items.map(item => <article key={item.id}><h2>{item.name}</h2><p>{item.address || item.region}</p></article>)}</div>}
    </div>
  );
}
