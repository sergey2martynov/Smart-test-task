# Smart-test-task — Geocoding Lambda

AWS Lambda function that geocodes U.S. addresses via the Google Geocoding API and caches results in DynamoDB for 30 days.

## Architecture

```
HTTP request
    │
    ▼
Lambda (Function.cs)
    │
    ├─ DynamoDbProvider ──► AddressLookup table  (address → place_id)
    │                   ──► Places table          (place_id → full JSON)
    │
    └─ GoogleGeoApiClient ──► SSM Parameter Store (API key)
                          ──► Google Geocoding API
```

**Caching strategy:** On the first request for an address the function calls Google and writes both tables. Subsequent requests for the same address (after normalisation: trimmed + lowercased) return the cached JSON without calling Google. Items expire automatically after 30 days via DynamoDB TTL.

## Prerequisites

### 1. Google Geocoding API key in SSM Parameter Store

The function reads the API key from:

```
/smart-test-task/google-geocode-api-key
```

Create it before deploying (replace `<YOUR_KEY>` with your actual key):

```bash
aws ssm put-parameter \
  --name "/smart-test-task/google-geocode-api-key" \
  --value "<YOUR_KEY>" \
  --type SecureString \
  --region eu-north-1
```


## Configuration

Environment variables are set in `template.yaml` and can be overridden per environment:

| Variable | Default | Description |
|---|---|---|
| `LOOKUP_TABLE_NAME` | `AddressLookup` | DynamoDB table mapping address → place_id |
| `PLACES_TABLE_NAME` | `Places` | DynamoDB table mapping place_id → full JSON |
| `CACHE_TTL_DAYS` | `30` | Cache lifetime in days |

## Deployment

Install the Lambda deploy tool (once):
```bash
dotnet tool install -g Amazon.Lambda.Tools
```

Build and deploy with SAM:
```bash
sam build
sam deploy --guided
```

Or deploy directly:
```bash
cd Smart-test-task
dotnet lambda deploy-function
```

## Invoking the endpoint

After deployment the Function URL is printed in the stack outputs. Query it with an `address` parameter:

```bash
curl "https://<function-url>.lambda-url.eu-north-1.on.aws/?address=1600+Amphitheatre+Pkwy,+Mountain+View,+CA"
```

### Sample response

```json
{
  "results": [
    {
      "address_components": [
        { "long_name": "Google Building 41", "short_name": "Google Building 41", "types": ["premise"] },
        { "long_name": "1600", "short_name": "1600", "types": ["street_number"] },
        { "long_name": "Amphitheatre Parkway", "short_name": "Amphitheatre Pkwy", "types": ["route"] },
        { "long_name": "Mountain View", "short_name": "Mountain View", "types": ["locality", "political"] },
        { "long_name": "California", "short_name": "CA", "types": ["administrative_area_level_1", "political"] },
        { "long_name": "United States", "short_name": "US", "types": ["country", "political"] },
        { "long_name": "94043", "short_name": "94043", "types": ["postal_code"] }
      ],
      "formatted_address": "Google Building 41, 1600 Amphitheatre Pkwy, Mountain View, CA 94043, USA",
      "geometry": {
        "location": { "lat": 37.4224864, "lng": -122.0855962 },
        "location_type": "ROOFTOP"
      },
      "place_id": "ChIJiSSC8QK6j4AR98Thup8mqTc",
      "types": ["premise", "street_address"]
    }
  ],
  "status": "OK"
}
```

### Error responses

| Status | Cause |
|---|---|
| `400` | `address` query parameter is missing or blank |
| `200` | Always returned for valid requests — check `status` in the body (`OK`, `ZERO_RESULTS`, etc.) |

## Running tests

```bash
dotnet test SMART-test-task.sln
```
