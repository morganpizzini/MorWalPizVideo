import { useEffect, useState } from "react";
import { travelService } from "@morwalpizvideo/services";
import type { TravelPlace, TravelPlaceType } from "@morwalpizvideo/models";

export default function Places() {
  const type: TravelPlaceType = window.location.pathname === "/lodging" ? "Lodging" : "Food";
  const [items, setItems] = useState<TravelPlace[]>([]);
  useEffect(() => { void travelService.places(type).then(data => setItems(data as TravelPlace[])); }, [type]);
  return (
    <div className="booking-page">
      <header className="booking-page-header"><p className="booking-kicker">{type}</p><h1>{type === "Lodging" ? "Places to sleep" : "Places to eat"}</h1></header>
      {items.length === 0 ? <section className="booking-empty"><h2>No places yet</h2><p>Add a useful option for fellow shooters.</p></section> :
        <div className="booking-list">{items.map(item => <article key={item.id}><h2>{item.name}</h2><p>{item.address}</p><strong>{item.averageRating.toFixed(1)} / 5</strong></article>)}</div>}
    </div>
  );
}
