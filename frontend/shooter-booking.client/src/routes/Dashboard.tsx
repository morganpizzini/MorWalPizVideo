import { Link, useLoaderData } from "react-router";
import { travelService } from "@morwalpizvideo/services";
import type { TravelDashboard } from "@morwalpizvideo/models";

export async function loader(): Promise<TravelDashboard> {
  return await travelService.dashboard() as TravelDashboard;
}

export default function Dashboard() {
  const data = useLoaderData() as TravelDashboard;
  const cards = [
    { title: "Where to sleep", text: "Shared lodging knowledge", to: "/lodging", count: data.placeCount },
    { title: "Where to eat", text: "Group-friendly food nearby", to: "/food", count: data.placeCount },
    { title: "Shooting ranges", text: "Tips from shooters who have been", to: "/ranges", count: data.rangeCount },
    { title: "Share a ride", text: "Find fellow attendees", to: "/rides", count: data.matchCount },
  ];
  return (
    <div className="booking-dashboard">
      <header className="booking-page-header">
        <p className="booking-kicker">Match travel</p>
        <h1>Plan the practical part.</h1>
      </header>
      {data.nextIntention && <section className="next-match"><strong>My next match</strong><span>{data.nextIntention.startArea}</span></section>}
      <div className="booking-card-grid">
        {cards.map(card => (
          <Link className="booking-card" key={card.to} to={card.to}>
            <h2>{card.title}</h2>
            <p>{card.text}</p>
          </Link>
        ))}
      </div>
    </div>
  );
}
