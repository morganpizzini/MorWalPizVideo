import { getMyFeedbackPage } from "@morwalpizvideo/services";
import type { LoaderFunctionArgs } from "react-router";
import { deferRouteData } from "../shared";

export function loader({ request }: LoaderFunctionArgs) {
  const searchParams = new URL(request.url).searchParams;
  const page = Number(searchParams.get("page") ?? 1);
  const pageSize = 10;

  if (!Number.isInteger(page) || page < 1 || page > 10000) {
    throw new Response("Invalid feedback page.", { status: 400 });
  }

  return deferRouteData(getMyFeedbackPage(page, pageSize));
}
