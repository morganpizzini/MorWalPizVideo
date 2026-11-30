FROM node:26-alpine  AS builder

WORKDIR /app
RUN npm install --global yarn@1.22.22

COPY package.json yarn.lock ./
COPY fe-packages/models/package.json ./fe-packages/models/
COPY fe-packages/services/package.json ./fe-packages/services/
COPY fe-packages/layout/package.json ./fe-packages/layout/
COPY shooter-booking.client/package.json ./shooter-booking.client/

RUN yarn install --frozen-lockfile

COPY fe-packages/models ./fe-packages/models
COPY fe-packages/services ./fe-packages/services
COPY fe-packages/layout ./fe-packages/layout
COPY shooter-booking.client ./shooter-booking.client

WORKDIR /app/fe-packages/models
RUN yarn build

WORKDIR /app/fe-packages/services
RUN yarn build

WORKDIR /app/fe-packages/layout
RUN yarn build

WORKDIR /app/shooter-booking.client
ARG VITE_API_BASE_URL
ENV VITE_API_BASE_URL=$VITE_API_BASE_URL
RUN VITE_API_BASE_URL= yarn build

FROM nginx:alpine

ARG VITE_API_BASE_URL
RUN test -n "$VITE_API_BASE_URL"
COPY shooter-booking.client/nginx.conf.template /etc/nginx/templates/default.conf.template
COPY --chmod=755 shooter-booking.client/19-api-origin.envsh /docker-entrypoint.d/19-api-origin.envsh
COPY --from=builder /app/shooter-booking.client/dist /usr/share/nginx/html

EXPOSE 80

CMD ["nginx", "-g", "daemon off;"]
