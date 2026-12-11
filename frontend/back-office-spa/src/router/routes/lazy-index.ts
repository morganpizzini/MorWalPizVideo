import { Outlet } from 'react-router';
import Home from '../../routes/Home';
import { createErrorElement, createRouteGroup } from '../utils';
import type { RouteConfig } from '../types';
import { lazyAction, lazyRoute } from '../lazyRoute';
import { getRoutePermissions } from '../../authorization/permissions';
import { withActionPermission, withDeferredPermission } from '../guards';
import { createAsyncRouteComponent } from '../asyncData';
import type { Channel } from '@morwalpizvideo/models';

const channelBreadcrumbHandle = {
  channelBreadcrumb: (channel: Channel | undefined) => channel?.id?.trim() || 'Channel',
};

const feature = (
  path: string,
  importer: Parameters<typeof lazyRoute>[0],
  options: RouteConfig = {}
): RouteConfig => ({
  path,
  ...options,
  ...lazyRoute(importer),
});

const indexFeature = (path: string, importer: Parameters<typeof lazyRoute>[0]): RouteConfig =>
  ({
    index: true,
    ...feature(path, importer),
  }) as RouteConfig;

const group = (
  path: string,
  actionImporter: Parameters<typeof lazyAction>[0],
  children: RouteConfig[]
): RouteConfig => ({
  ...createRouteGroup(path, { children }),
  ...lazyAction(actionImporter),
});

const actionFeature = (path: string, importer: Parameters<typeof lazyAction>[0]): RouteConfig => ({
  path,
  ...lazyAction(importer),
});

const routeDefinitions: RouteConfig[] = [
  { index: true, path: '', Component: Home, errorElement: createErrorElement() },
  feature('diagnostics', () => import('../../routes/diagnostics'), {
    errorElement: createErrorElement(),
  }),
  feature('script-studio', () => import('../../routes/scriptStudio'), {
    errorElement: createErrorElement(),
  }),
  feature('ai-workflows', () => import('../../routes/aiWorkflows'), {
    errorElement: createErrorElement(),
  }),
  feature('profile', () => import('../../routes/profile'), { errorElement: createErrorElement() }),
  {
    path: 'email-history',
    Component: Outlet,
    errorElement: createErrorElement(),
    children: [
      indexFeature('', () => import('../../routes/emailHistory/index')),
      feature(':id', () => import('../../routes/emailHistory/detail')),
    ],
  },
  {
    path: 'feedback',
    Component: Outlet,
    errorElement: createErrorElement(),
    children: [
      indexFeature('', () => import('../../routes/feedback/index')),
      feature(':id', () => import('../../routes/feedback/detail')),
    ],
  },
  feature('travel-reports', () => import('../../routes/travelReports')),
  feature('dashboard-actions', () => import('../../routes/dashboardActions'), {
    errorElement: createErrorElement(),
  }),
  {
    path: 'my-channel',
    Component: Outlet,
    errorElement: createErrorElement(),
    children: [
      indexFeature('', () => import('../../routes/channels/self/detail')),
      feature('edit', () => import('../../routes/channels/self/edit')),
    ],
  },
  {
    path: 'rbac',
    Component: Outlet,
    errorElement: createErrorElement(),
    children: [
      indexFeature('', () => import('../../routes/rbac')),
      feature('users', () => import('../../routes/rbac/UsersPage')),
      feature('users/create', () => import('../../routes/rbac/UserCreatePage')),
      feature('users/:id', () => import('../../routes/rbac/UsersDetailPage')),
      feature('users/:id/edit', () => import('../../routes/rbac/UserEditPage')),
      feature('groups', () => import('../../routes/rbac/GroupsPage')),
      feature('groups/create', () => import('../../routes/rbac/GroupCreatePage')),
      feature('groups/:id', () => import('../../routes/rbac/GroupDetailPage')),
      feature('groups/:id/edit', () => import('../../routes/rbac/GroupEditPage')),
    ],
  },
  group('calendarevents', () => import('../../routes/calendarEvents/index'), [
    indexFeature('', () => import('../../routes/calendarEvents/index')),
    feature('create', () => import('../../routes/calendarEvents/create')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/calendarEvents/detail')),
        feature('edit', () => import('../../routes/calendarEvents/edit')),
      ],
    },
  ]),
  group('reservationevents', () => import('../../routes/reservationEvents/index'), [
    indexFeature('', () => import('../../routes/reservationEvents/index')),
    feature(':id', () => import('../../routes/reservationEvents/detail')),
  ]),
  group('querylinks', () => import('../../routes/queryLinks/index'), [
    indexFeature('', () => import('../../routes/queryLinks/index')),
    feature('create', () => import('../../routes/queryLinks/create')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/queryLinks/detail')),
        feature('edit', () => import('../../routes/queryLinks/edit')),
      ],
    },
  ]),
  group('quicklinks', () => import('../../routes/quickLinks/index'), [
    indexFeature('', () => import('../../routes/quickLinks/index')),
    feature('create', () => import('../../routes/quickLinks/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/quickLinks/detail')),
        feature('edit', () => import('../../routes/quickLinks/form')),
      ],
    },
  ]),
  group('pages', () => import('../../routes/pages/index'), [
    indexFeature('', () => import('../../routes/pages/index')),
    feature('create', () => import('../../routes/pages/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/pages/detail')),
        feature('edit', () => import('../../routes/pages/form')),
      ],
    },
  ]),
  feature('navigation', () => import('../../routes/navigation'), {
    errorElement: createErrorElement(),
  }),
  feature('blogposts', () => import('../../routes/blog'), { errorElement: createErrorElement() }),
  feature('blog-interactions', () => import('../../routes/blogInteractions'), {
    errorElement: createErrorElement(),
  }),
  {
    path: 'public-accounts',
    Component: Outlet,
    errorElement: createErrorElement(),
    children: [
      indexFeature('', () => import('../../routes/publicAccounts')),
      feature(':id', () => import('../../routes/publicAccounts/detail')),
    ],
  },
  feature('blogposts/create', () => import('../../routes/blog/form'), {
    errorElement: createErrorElement(),
  }),
  feature('blogposts/:id', () => import('../../routes/blog/alias')),
  feature('blogposts/:id/edit', () => import('../../routes/blog/form'), {
    errorElement: createErrorElement(),
    handle: {
      breadcrumb: (post: { draft?: { title?: string } } | undefined) =>
        post?.draft?.title?.trim() || 'Article',
    },
  }),
  group('shortlinks', () => import('../../routes/shortLinks/index'), [
    indexFeature('', () => import('../../routes/shortLinks/index')),
    feature('create', () => import('../../routes/shortLinks/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/shortLinks/detail')),
        feature('edit', () => import('../../routes/shortLinks/form')),
      ],
    },
  ]),
  group('channels', () => import('../../routes/channels/index'), [
    indexFeature('', () => import('../../routes/channels/index')),
    feature('create', () => import('../../routes/channels/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        {
          ...indexFeature('', () => import('../../routes/channels/detail')),
          handle: channelBreadcrumbHandle,
        },
        feature('edit', () => import('../../routes/channels/form'), {
          handle: channelBreadcrumbHandle,
        }),
      ],
    },
  ]),
  group('channelnews', () => import('../../routes/channelNews/index'), [
    indexFeature('', () => import('../../routes/channelNews/index')),
    feature('create', () => import('../../routes/channelNews/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [feature('edit', () => import('../../routes/channelNews/form'))],
    },
  ]),
  group('editorialproductioncards', () => import('../../routes/editorialProductionCards/index'), [
    indexFeature('', () => import('../../routes/editorialProductionCards/index')),
    feature('create', () => import('../../routes/editorialProductionCards/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/editorialProductionCards/detail')),
        feature('edit', () => import('../../routes/editorialProductionCards/form')),
      ],
    },
  ]),
  feature('push', () => import('../../routes/push'), {
    errorElement: createErrorElement(),
  }),
  group('newsletters', () => import('../../routes/newsletters'), [
    indexFeature('', () => import('../../routes/newsletters')),
  ]),
  group('categories', () => import('../../routes/categories/index'), [
    indexFeature('', () => import('../../routes/categories/index')),
    feature('create', () => import('../../routes/categories/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/categories/detail')),
        feature('edit', () => import('../../routes/categories/form')),
      ],
    },
  ]),
  {
    path: 'videos',
    Component: Outlet,
    errorElement: createErrorElement(),
    children: [
      indexFeature('', () => import('../../routes/videos/index')),
      feature('import', () => import('../../routes/videos/import')),
      feature('translate', () => import('../../routes/videos/translate')),
      {
        path: ':id',
        Component: Outlet,
        children: [
          indexFeature('', () => import('../../routes/videos/detail')),
          feature('edit', () => import('../../routes/videos/edit')),
        ],
      },
    ],
  },
  {
    path: 'images',
    Component: Outlet,
    errorElement: createErrorElement(),
    children: [
      indexFeature('', () => import('../../routes/images/index')),
      feature('upload', () => import('../../routes/images/upload')),
      feature('upload-multiple', () => import('../../routes/images/upload-multiple')),
    ],
  },
  group('galleries', () => import('../../routes/galleries/index'), [
    indexFeature('', () => import('../../routes/galleries/index')),
    feature('create', () => import('../../routes/galleries/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/galleries/detail')),
        feature('edit', () => import('../../routes/galleries/form')),
      ],
    },
  ]),
  group('morwalpizconfigurations', () => import('../../routes/morwalpizconfigurations/index'), [
    indexFeature('', () => import('../../routes/morwalpizconfigurations/index')),
    feature('create', () => import('../../routes/morwalpizconfigurations/create')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/morwalpizconfigurations/detail')),
        feature('edit', () => import('../../routes/morwalpizconfigurations/edit')),
      ],
    },
  ]),
  group('productcategories', () => import('../../routes/productCategories/index'), [
    indexFeature('', () => import('../../routes/productCategories/index')),
    feature('create', () => import('../../routes/productCategories/form')),
    feature(':categoryId/edit', () => import('../../routes/productCategories/form')),
  ]),
  group('sponsors', () => import('../../routes/sponsors/index'), [
    indexFeature('', () => import('../../routes/sponsors/index')),
    feature('create', () => import('../../routes/sponsors/form')),
    feature(':sponsorId/edit', () => import('../../routes/sponsors/form')),
  ]),
  group('products', () => import('../../routes/products/index'), [
    indexFeature('', () => import('../../routes/products/index')),
    feature('create', () => import('../../routes/products/form')),
    {
      path: ':productId',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/products/detail')),
        feature('edit', () => import('../../routes/products/form')),
      ],
    },
  ]),
  group('compilations', () => import('../../routes/compilations/index'), [
    indexFeature('', () => import('../../routes/compilations/index')),
    feature('create', () => import('../../routes/compilations/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/compilations/detail')),
        feature('edit', () => import('../../routes/compilations/form')),
      ],
    },
  ]),
  group('customforms', () => import('../../routes/customForms/index'), [
    indexFeature('', () => import('../../routes/customForms/index')),
    feature('create', () => import('../../routes/customForms/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/customForms/detail')),
        feature('edit', () => import('../../routes/customForms/form')),
      ],
    },
  ]),
  group('surveys', () => import('../../routes/surveys/index'), [
    indexFeature('', () => import('../../routes/surveys/index')),
    feature('create', () => import('../../routes/surveys/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [feature('edit', () => import('../../routes/surveys/form'))],
    },
  ]),
  group('insights', () => import('../../routes/insights/index'), [
    indexFeature('', () => import('../../routes/insights/landing')),
    feature('topics', () => import('../../routes/insights/index')),
    feature('topics/create', () => import('../../routes/insights/form')),
    feature('comments', () => import('../../routes/insights/comments')),
    feature('create', () => import('../../routes/insights/form')),
    feature('news/:newsId', () => import('../../routes/insights/news')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/insights/detail')),
        feature('edit', () => import('../../routes/insights/form')),
        actionFeature('scan-news', () => import('../../routes/insights/scan-news/action')),
      ],
    },
  ]),
  group('keys', () => import('../../routes/apiKeys/index'), [
    indexFeature('', () => import('../../routes/apiKeys/index')),
    feature('create', () => import('../../routes/apiKeys/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/apiKeys/detail')),
        feature('edit', () => import('../../routes/apiKeys/form')),
      ],
    },
  ]),
  group('ask', () => import('../../routes/ask'), [
    indexFeature('', () => import('../../routes/ask')),
    feature('create', () => import('../../routes/ask/create')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/ask/detail')),
        feature('edit', () => import('../../routes/ask/edit')),
      ],
    },
  ]),
  group('partners', () => import('../../routes/partners/index'), [
    indexFeature('', () => import('../../routes/partners/index')),
    feature('create', () => import('../../routes/partners/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/partners/detail')),
        feature('edit', () => import('../../routes/partners/form')),
      ],
    },
  ]),
  group('campaigns', () => import('../../routes/campaigns/index'), [
    indexFeature('', () => import('../../routes/campaigns/index')),
    feature('create', () => import('../../routes/campaigns/form')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/campaigns/detail')),
        feature('edit', () => import('../../routes/campaigns/form')),
      ],
    },
  ]),
  group('faq', () => import('../../routes/faq'), [
    indexFeature('', () => import('../../routes/faq')),
    feature('create', () => import('../../routes/faq/form')),
    feature('categories', () => import('../../routes/faq/categories')),
    feature('candidates', () => import('../../routes/faq/candidates')),
    {
      path: ':id',
      Component: Outlet,
      children: [
        indexFeature('', () => import('../../routes/faq/detail')),
        feature('edit', () => import('../../routes/faq/form')),
      ],
    },
  ]),
  feature('*', () => import('../../routes/notFound')),
];

function protectRoute(route: RouteConfig, parentPath = ''): RouteConfig {
  const currentPath = [parentPath, route.path].filter(Boolean).join('/');
  const loaderPermissions = getRoutePermissions(currentPath, false);
  const actionPermissions = getRoutePermissions(currentPath, true);
  const lazy = typeof route.lazy === 'function' ? route.lazy : undefined;

  return {
    ...route,
    loader:
      typeof route.loader === 'function'
        ? withDeferredPermission(loaderPermissions, route.loader)
        : undefined,
    action:
      typeof route.action === 'function'
        ? withActionPermission(actionPermissions, route.action)
        : undefined,
    lazy: lazy
      ? async () => {
          const resolved = await lazy();
          return {
            ...resolved,
            loader:
              typeof resolved.loader === 'function'
                ? withDeferredPermission(loaderPermissions, resolved.loader)
                : undefined,
            Component:
              typeof resolved.loader === 'function' && resolved.Component
                ? createAsyncRouteComponent(resolved.Component)
                : resolved.Component,
            action:
              typeof resolved.action === 'function'
                ? withActionPermission(actionPermissions, resolved.action)
                : undefined,
          };
        }
      : undefined,
    children: route.children?.map(child => protectRoute(child, currentPath)),
  } as RouteConfig;
}

export const protectedRoutes = routeDefinitions.map(route => protectRoute(route));
