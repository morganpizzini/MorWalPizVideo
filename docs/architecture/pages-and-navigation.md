# Pages and Navigation

This document is the current feature reference for the Pages and Navigation slices.
Runtime controllers, contracts, and the current Mongo index manifest are authoritative
when this document and an older sample disagree.

## Structured Blog Delivery Status

The structured blog is implemented in the worktree as a separate aggregate, not an
extension of Page HTML or ChannelNews. Public browser routes are `/blog` and
`/blog/:slug`; ServerAPI serves published-only `/api/blog` and `/api/blog/{slug}`.
Public ownership resolves configured `YouTubeChannelId` through the existing channel
lookup to `YTChannel.ChannelId`, not a Mongo ObjectId or visitor override.
BackOffice `/api/blogposts` and admin `/blogposts`, `/blogposts/create`,
`/blogposts/:id/edit` use ChannelContext / `X-Channel-Id` and the existing Pages
operation permissions; publishing/unpublishing requires `pages.manage`.

See [Structured Blog](structured-blog.md) for canonical JSON, Puck/Tiptap editing,
revision-checked draft/published snapshots, frozen published slugs, retained media,
lowercase blog cache tags and lazy first-write Mongo uniqueness provisioning. Blog's
index is not part of the Page index manifest described below.

Navigation uses an explicitly configured `Internal` link to `/blog`, without a new
type, automatic entries or channel endpoint configuration. This persisted navigation
data cannot be guaranteed or changed by source-only Blog work; operators must configure
the link for each active channel. Existing page URLs,
Page/ChannelNews routes and navigation behavior below remain unchanged.

The completion pass verified 17 admin/shared blog tests, 4 public tests, 4 strict
compatibility tests, shared builds, public client/SSR builds and admin Vite bundling.
The full admin build remains blocked by eight errors outside blog. Workspace audit
has 46 advisory-path findings (2 low, 18 moderate, 26 high); only the isolated probe
is audit-zero. Real Mongo/upload/media cleanup and browser desktop/mobile gates remain
as documented in Structured Blog. This is implementation status, not deployment approval.

## Behavior and Ownership

- The public browser route is `/pages/{url}`. It does not carry public channel identity.
  ServerAPI resolves the URL through anonymous `GET /api/pages/{url}` and returns only
  `PagePublicContract`, which omits `ChannelId` and `Status`.
- Page URLs are normalized by trimming whitespace and surrounding slashes, then applying
  invariant lowercase. Valid URLs are ASCII slugs from 1 to 120 characters. They are
  globally unique across channel owners through the `pages_url.unique` manifest entry,
  collection `pages`, and unique index `ux_pages_url_ci`.
- BackOffice page administration is channel-scoped. The selected channel is sent as
  `X-Channel-Id`; page reads, writes, image operations, and navigation page references
  are restricted to that channel. A duplicate URL in another channel is a conflict even
  though administrative ownership remains channel-specific.
- `Draft` pages are available to authorized BackOffice users only. Only `Published`
  pages can be resolved publicly or projected into public navigation.

## Navigation Rules

- `ChannelNavigation` is owned by a channel, with one configuration per channel through
  `navigation_channel.unique`. The single-site public application has one active public
  navigation: `GET /api/navigation` returns a conflict if more than one active channel
  navigation exists.
- Header and footer items preserve `displayOrder`. Footer items also have a zero-based
  `column`; the configured footer column count is between 1 and 8.
- Item types are `Page`, `Internal`, and `External`. Page items reference a page in the
  selected channel and become `/pages/{url}` links publicly. Internal targets must start
  with one slash and contain no backslash. External targets must be absolute `http` or
  `https` URLs without credentials and open in a new tab.
- Public projection filters page items to published pages. A missing, draft, or otherwise
  unavailable page reference is omitted; internal and external items remain in their
  configured order and footer column.

## Page Content and Media

- Page metadata is stored in MongoDB. The page record includes title, normalized URL,
  status, HTML content, optional thumbnail URL and video ID, timestamps, and inline image
  metadata. Uploaded image bytes are stored in Azure Blob Storage under the configured
  `BlobStorage:PageContainerName`; Mongo stores the storage key, public URL, content type,
  dimensions, and alt text.
- Page image uploads use `POST /api/pages/{id}/images` and deletions use
  `DELETE /api/pages/{id}/images/{imageIndex}`. Images are auto-oriented and encoded as
  JPEG. The processor resizes proportionally to a maximum 1920-pixel long side and does
  not upscale smaller images.
- Deleting a page removes the Mongo page, removes page-reference items from every
  navigation configuration, and deletes all of the page's inline image blobs. Deleting an
  individual image removes its blob after updating the Mongo metadata.

## HTML Sanitization

Page HTML is sanitized before persistence. The tag allowlist is:

`p`, `br`, `strong`, `em`, `u`, `s`, `ol`, `ul`, `li`, `a`, `h2`, `h3`, `h4`,
`blockquote`, `div`, `figure`, `figcaption`, and `img`.

Allowed attributes are deliberately narrow: safe `href` values on links, `_blank` or
`_self` link targets, the exact `noopener noreferrer` relation, `alt` on images, and
`class` values `page-columns` or `page-column` on `div` elements. Image `src` values
must be absolute HTTP(S) URLs without credentials and must match an image public URL
already registered in the page's inline image metadata. Scripts, styles, embedded content,
event handlers, unsafe links, and unapproved image URLs are removed.

## API and Contracts

### BackOffice

The protected, channel-scoped controller routes are:

| Method | Route | Contract or purpose |
| --- | --- | --- |
| GET | `/api/pages` | List `PageContract` values for the selected channel. |
| GET | `/api/pages/{id}` | Read one channel-owned `PageContract`. |
| POST | `/api/pages` | Create from `PageRequest`; returns `PageContract`. |
| PUT | `/api/pages/{id}` | Update from `PageRequest`; returns `PageContract`. |
| DELETE | `/api/pages/{id}` | Delete the page and its dependent references/media. |
| POST | `/api/pages/{id}/images` | Multipart image upload; returns `PageImageContract` values. |
| DELETE | `/api/pages/{id}/images/{imageIndex}` | Delete one image; returns remaining `PageImageContract` values. |
| GET | `/api/navigation` | Read the selected channel's `ChannelNavigationContract`. |
| PUT | `/api/navigation` | Save the selected channel's `NavigationRequest`; returns `ChannelNavigationContract`. |

### Public ServerAPI

| Method | Route | Contract or purpose |
| --- | --- | --- |
| GET | `/api/pages/{url}` | Anonymous published page lookup; returns `PagePublicContract` or 404. |
| GET | `/api/navigation` | Anonymous single-site public navigation; returns `PublicNavigationContract`, null, or 409 when misconfigured. |

`PageContract` and `PagePublicContract` intentionally differ: the public contract does
not expose channel ownership, status, or storage keys. Navigation responses expose page,
internal, and external target URLs; public external items are marked `OpenInNewTab`.

## Frontend Surfaces

- The BackOffice SPA exposes `/pages`, `/pages/create`, `/pages/:id`, and
  `/pages/:id/edit`, plus `/navigation`. These routes continue to use the selected
  channel in `X-Channel-Id`; the selected-channel self channel route links to them
  without accepting an arbitrary channel ID. The page editor handles title, public slug,
  Draft/Published status, thumbnail/video fields, sanitized rich HTML, image upload and
  insertion, image previews, and image deletion. The navigation editor manages active
  state, header/footer order, footer columns, and all three item types.
- The public frontend loads `/pages/:url` through the page API loader. The root layout
  fetches public navigation once through its navigation provider. Header and footer render
  their configured items, and the home view also renders the configured header items.
  Page links use client routing; external links use a new tab with `noopener noreferrer`.

## Cache and Index Operations

- Public page reads use the `Pages` output-cache tag and vary by the `url` route value.
  Public navigation uses the `Navigation` output-cache tag.
- Page mutations reset and purge both page and navigation cache tags because page status,
  URL, deletion, and navigation references can affect both public surfaces. Navigation
  mutations reset and purge the navigation tags.
- BackOffice initializes the `pages_url.unique` / `ux_pages_url_ci` index
  through the post-deploy endpoint in
  [ADR-034](adr/ADR-034-post-deploy-mongo-index-initialization.md). A workflow
  warning or successful deploy does not prove the index exists; inspect the
  authenticated audit result and resolve duplicate normalized URLs if
  creation fails. The legacy `pages_url` / `ix_pages_url` pair is a removal key
  only and is not a current apply key.