// =============================================================================
//  Front Door WAF policy — COMP-003 TASK-002
// -----------------------------------------------------------------------------
//  Policy composition:
//    - DefaultRuleSet 2.1           (OWASP core)
//    - BotManagerRuleSet 1.0        (Microsoft managed bot signatures)
//    - Custom rules
//        - Rate limiting (two tiers)
//        - EEA-only geofence
//        - Path allow-list
//
//  Mode:
//    - Prevention  — prod
//    - Detection   — dev + staging (log only, don't block while we tune exclusions)
//
//  Exclusions live in docs/security/waf-exclusions.md — every one of them has
//  an owner + an expiry date. A PR check fails if the file is stale.
// =============================================================================

@description('Azure region — WAF policies for Front Door live at the global scope.')
param location string = 'global'

@description('Environment short code — controls Prevention (prod) vs Detection (non-prod).')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('WAF policy name. Shared names across envs keep the portal view tidy.')
param policyName string = 'wafp-vorespant-${environmentName}'

@description('Rate limit for /api/v1/auth/* endpoints — per IP, per 5-minute window.')
param authRateLimit int = 600

@description('Global rate limit across all endpoints — per IP, per 5-minute window.')
param globalRateLimit int = 6000

@description('Countries to allow. Defaults to EEA members; extend via a change ticket.')
param allowedCountries array = [
  'DK', 'SE', 'NO', 'FI', 'IS', 'IE', 'DE', 'FR', 'NL', 'BE', 'LU', 'AT', 'IT', 'ES', 'PT'
  'PL', 'CZ', 'SK', 'HU', 'SI', 'HR', 'BG', 'RO', 'GR', 'CY', 'MT', 'LT', 'LV', 'EE', 'LI'
]

var tags = {
  product:     'vorespant'
  component:   'frontdoor-waf'
  managed_by:  'bicep'
  environment: environmentName
}

var wafMode = environmentName == 'prod' ? 'Prevention' : 'Detection'

resource policy 'Microsoft.Network/FrontDoorWebApplicationFirewallPolicies@2022-05-01' = {
  name: policyName
  location: location
  sku: { name: 'Premium_AzureFrontDoor' }
  tags: tags
  properties: {
    policySettings: {
      enabledState: 'Enabled'
      mode: wafMode
      requestBodyCheck: 'Enabled'
      // Custom block response — returns JSON the frontend can surface nicely
      customBlockResponseStatusCode: 403
      customBlockResponseBody: base64('{"error":"blocked-by-waf","message":"Request blocked by security policy. Contact support with the reference id if you believe this is in error."}')
      redirectUrl: null
    }

    managedRules: {
      managedRuleSets: [
        {
          ruleSetType: 'Microsoft_DefaultRuleSet'
          ruleSetVersion: '2.1'
          ruleSetAction: 'Block'
          // Exclusions catalogued in docs/security/waf-exclusions.md
          exclusions: []
          ruleGroupOverrides: [
            // SQLI — tighten the more aggressive sub-rules in prod
            {
              ruleGroupName: 'SQLI'
              rules: [
                { ruleId: '942200', enabledState: 'Enabled', action: 'Block' }
                { ruleId: '942260', enabledState: 'Enabled', action: 'Block' }
                // 942110 triggers on legitimate URL-encoded single-quote chars
                // in some user-supplied query strings — monitor first, block later
                { ruleId: '942110', enabledState: 'Enabled', action: environmentName == 'prod' ? 'Log' : 'Log' }
              ]
            }
          ]
        }
        {
          ruleSetType: 'Microsoft_BotManagerRuleSet'
          ruleSetVersion: '1.0'
          ruleSetAction: 'Block'
          exclusions: []
          ruleGroupOverrides: []
        }
      ]
    }

    customRules: {
      rules: [
        // -- Rate limit: auth endpoints ---------------------------------------
        {
          name: 'RateLimitAuth'
          priority: 10
          enabledState: 'Enabled'
          ruleType: 'RateLimitRule'
          rateLimitDurationInMinutes: 5
          rateLimitThreshold: authRateLimit
          action: 'Block'
          matchConditions: [
            {
              matchVariable: 'RequestUri'
              operator: 'Contains'
              negateCondition: false
              matchValue: [ '/api/v1/auth/' ]
              transforms: [ 'Lowercase' ]
            }
          ]
        }
        // -- Rate limit: global ----------------------------------------------
        {
          name: 'RateLimitGlobal'
          priority: 20
          enabledState: 'Enabled'
          ruleType: 'RateLimitRule'
          rateLimitDurationInMinutes: 5
          rateLimitThreshold: globalRateLimit
          action: 'Block'
          matchConditions: [
            {
              matchVariable: 'RequestUri'
              operator: 'RegEx'
              negateCondition: false
              matchValue: [ '.*' ]
              transforms: []
            }
          ]
        }
        // -- Geofence (allow-list EEA) ---------------------------------------
        {
          name: 'GeofenceEEA'
          priority: 30
          enabledState: 'Enabled'
          ruleType: 'MatchRule'
          action: 'Block'
          matchConditions: [
            {
              matchVariable: 'RemoteAddr'
              operator: 'GeoMatch'
              negateCondition: true
              matchValue: allowedCountries
              transforms: []
            }
          ]
        }
        // -- Path allow-list --------------------------------------------------
        //    Reject anything not under /api, /auth-redirect, or the standard
        //    crawler paths. Prevents fuzzing and reduces the managed-rule
        //    evaluation surface.
        {
          name: 'PathAllowList'
          priority: 40
          enabledState: 'Enabled'
          ruleType: 'MatchRule'
          action: 'Block'
          matchConditions: [
            {
              matchVariable: 'RequestUri'
              operator: 'RegEx'
              negateCondition: true
              matchValue: [ '^/(api($|/)|auth-redirect|logout|robots\\.txt|favicon\\.ico|$)' ]
              transforms: [ 'Lowercase' ]
            }
          ]
        }
      ]
    }
  }
}

output wafPolicyId string = policy.id
output wafPolicyName string = policy.name
output wafMode string = wafMode
