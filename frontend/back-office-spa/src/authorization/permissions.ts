export const permissions = {
  backoffice: { access: 'backoffice.access', manageAll: 'backoffice.manageall' },
  users: {
    view: 'users.view',
    manage: 'users.manage',
    create: 'users.create',
    update: 'users.update',
    delete: 'users.delete',
    permissionsManage: 'users.permissions.manage',
  },
  publicAccounts: {
    view: 'publicaccounts.view',
    disable: 'publicaccounts.disable',
    delete: 'publicaccounts.delete',
  },
  feedback: { view: 'feedback.view', manage: 'feedback.manage' },
  travelReports: { view: 'travelreports.view', manage: 'travelreports.manage' },
  emailHistory: { view: 'emails.history.view' },
  blogInteractions: {
    view: 'blog.interactions.view',
    moderate: 'blog.comments.moderate',
    accessManage: 'portalaccess.manage',
    manage: 'blog.interactions.manage',
  },
  videos: {
    view: 'videos.view',
    manage: 'videos.manage',
    create: 'videos.create',
    update: 'videos.update',
    delete: 'videos.delete',
    import: 'videos.import',
    translate: 'videos.translate',
    publish: 'videos.publish',
  },
  channels: { ...resourcePermissions('channels'), admin: 'channels.admin' },
  channelnews: resourcePermissions('channelnews'),
  editorialproductioncards: resourcePermissions('editorialproductioncards'),
  categories: resourcePermissions('categories'),
  images: resourcePermissions('images'),
  calendar: resourcePermissions('calendar'),
  shortlinks: resourcePermissions('shortlinks'),
  querylinks: resourcePermissions('querylinks'),
  quicklinks: resourcePermissions('quicklinks'),
  pages: resourcePermissions('pages'),
  navigation: { ...resourcePermissions('navigation'), update: 'navigation.update' },
  forms: resourcePermissions('forms'),
  insights: { ...resourcePermissions('insights'), scan: 'insights.scan' },
  apikeys: resourcePermissions('apikeys'),
  configurations: resourcePermissions('configurations'),
  productcategories: resourcePermissions('productcategories'),
  sponsors: resourcePermissions('sponsors'),
  products: resourcePermissions('products'),
  compilations: resourcePermissions('compilations'),
  ask: {
    view: 'ask.view',
    manage: 'ask.manage',
    create: 'ask.create',
    update: 'ask.update',
    moderate: 'ask.moderate',
  },
  faq: { view: 'faq.view', manage: 'faq.manage', candidates: 'faq.candidates' },
  partners: resourcePermissions('partners'),
  campaigns: resourcePermissions('campaigns'),
  push: { platformSend: 'push.platform.send' },
  diagnostics: { view: 'diagnostics.view' },
  aiPrompts: {
    view: 'ai.prompts.view',
    edit: 'ai.prompts.edit',
    evaluate: 'ai.prompts.evaluate',
    activate: 'ai.prompts.activate',
  },
  scripts: {
    studio: 'scripts.studio',
    globalPromptManage: 'scripts.globalprompt.manage',
    quotaManage: 'scripts.quota.manage',
  },
} as const;

function resourcePermissions(resource: string) {
  return {
    view: `${resource}.view`,
    manage: `${resource}.manage`,
    create: `${resource}.create`,
    update: `${resource}.update`,
    delete: `${resource}.delete`,
  } as const;
}

export function hasPermission(
  effectivePermissions: readonly string[],
  requiredPermissions: readonly string[]
): boolean {
  const normalized = new Set(effectivePermissions.map(permission => permission.toLowerCase()));
  return (
    normalized.has(permissions.backoffice.manageAll) ||
    requiredPermissions.some(permission => normalized.has(permission))
  );
}

type StandardResource = ReturnType<typeof resourcePermissions>;

const routeResources: Record<string, StandardResource> = {
  calendarevents: permissions.calendar,
  reservationevents: permissions.calendar,
  querylinks: permissions.querylinks,
  quicklinks: permissions.quicklinks,
  pages: permissions.pages,
  blogposts: permissions.pages,
  navigation: permissions.navigation,
  shortlinks: permissions.shortlinks,
  channels: permissions.channels,
  channelnews: permissions.channelnews,
  editorialproductioncards: permissions.editorialproductioncards,
  categories: permissions.categories,
  images: permissions.images,
  galleries: permissions.images,
  morwalpizconfigurations: permissions.configurations,
  productcategories: permissions.productcategories,
  sponsors: permissions.sponsors,
  products: permissions.products,
  compilations: permissions.compilations,
  customforms: permissions.forms,
  surveys: permissions.forms,
  insights: permissions.insights,
  keys: permissions.apikeys,
  ask: { ...permissions.ask, delete: 'ask.delete' },
  faq: resourcePermissions('faq'),
  partners: permissions.partners,
  campaigns: permissions.campaigns,
};

export function getRoutePermissions(path: string, action: boolean): readonly string[] {
  const segments = path.split('/').filter(Boolean);
  const module = segments[0] ?? '';

  if (!module) return [permissions.backoffice.access];
  if (module === '*') return [permissions.backoffice.access];
  if (module === 'profile') return [permissions.backoffice.access];
  if (module === 'dashboard-actions') return [permissions.backoffice.access];
  if (module === 'public-accounts')
    return [
      permissions.publicAccounts.view,
      permissions.blogInteractions.view,
      permissions.blogInteractions.accessManage,
    ];
  if (module === 'feedback') return action
    ? [permissions.feedback.manage]
    : [permissions.feedback.view, permissions.feedback.manage];
  if (module === 'travel-reports') return action
    ? [permissions.travelReports.manage]
    : [permissions.travelReports.view, permissions.travelReports.manage];
  if (module === 'email-history') return [permissions.emailHistory.view];
  if (module === 'blog-interactions')
    return [permissions.blogInteractions.view, permissions.blogInteractions.moderate];
  if (module === 'my-channel') return [permissions.backoffice.access];
  if (module === 'newsletters') return [permissions.backoffice.access];
  // Channel owners reach the channel broadcast section with plain backoffice access; the platform section inside
  // the page is gated separately by push.platform.send, mirroring the server.
  if (module === 'push') return [permissions.backoffice.access];
  if (module === 'diagnostics') return [permissions.diagnostics.view];
  if (module === 'ai-workflows')
    return action
      ? [permissions.aiPrompts.edit, permissions.aiPrompts.evaluate, permissions.aiPrompts.activate]
      : [
          permissions.aiPrompts.view,
          permissions.aiPrompts.edit,
          permissions.aiPrompts.evaluate,
          permissions.aiPrompts.activate,
        ];
  if (module === 'script-studio') return [permissions.scripts.studio];
  if (module === 'rbac') {
    if (segments[1] === 'groups') return [permissions.users.permissionsManage];
    if (segments[1] === 'users' && segments.includes('create'))
      return [permissions.users.create, permissions.users.manage];
    if (segments[1] === 'users' && segments.includes('edit'))
      return [permissions.users.update, permissions.users.manage];
    return [permissions.users.view, permissions.users.manage, permissions.users.permissionsManage];
  }

  if (module === 'videos') {
    if (segments.includes('import')) return [permissions.videos.import, permissions.videos.manage];
    if (segments.includes('translate'))
      return [permissions.videos.translate, permissions.videos.manage];
    if (segments.includes('edit')) return [permissions.videos.update, permissions.videos.manage];
    if (action) return [permissions.videos.delete, permissions.videos.manage];
    return [permissions.videos.view, permissions.videos.manage];
  }

  const resource = routeResources[module];
  if (!resource) throw new Error(`Protected route module "${module}" has no permission mapping.`);
  if (module === 'channels' && (segments.length === 1 || segments.includes('create'))) {
    return [permissions.channels.admin];
  }
  if (module === 'navigation')
    return action
      ? [permissions.navigation.update, permissions.navigation.manage]
      : [permissions.navigation.view, permissions.navigation.manage];
  if (module === 'insights' && segments.includes('scan-news')) {
    return [permissions.insights.scan, permissions.insights.manage];
  }
  if (
    module === 'insights' &&
    (segments.includes('comments') || segments.includes('analyze-comments'))
  ) {
    return [permissions.insights.scan, permissions.insights.manage];
  }
  if (module === 'ask' && action && segments.includes(':id') && !segments.includes('edit')) {
    return [permissions.ask.moderate, permissions.ask.manage];
  }
  if (module === 'faq' && segments.includes('candidates'))
    return [permissions.faq.candidates, permissions.faq.manage];
  if (segments.includes('create')) return [resource.create, resource.manage];
  if (segments.includes('edit') || segments.some(segment => segment.startsWith(':') && action)) {
    return [resource.update, resource.manage];
  }
  if (action) return [resource.delete, resource.manage];
  return [resource.view, resource.manage];
}
