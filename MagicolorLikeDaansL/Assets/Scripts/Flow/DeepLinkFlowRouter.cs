using System;
using System.Collections.Generic;
using UnityEngine;

public class DeepLinkFlowRouter : MonoBehaviour
{
    [Serializable]
    private struct ItemRoute
    {
        public string itemId;
        public BodyPartId bodyPart;
    }

    [Header("References")]
    [SerializeField] private CustomizeController customizeController;
    [Header("Route Behavior")]
    [SerializeField] private bool processInitialDeepLink = true;
    [SerializeField] private bool autoOpenCameraAfterRoute = true;
    [SerializeField] private string[] queryKeys = { "item", "itemId", "part", "template" };
    [Header("Item Mapping")]
    [SerializeField] private ItemRoute[] itemRoutes =
    {
        new ItemRoute { itemId = "head_01", bodyPart = BodyPartId.Head },
        new ItemRoute { itemId = "body_01", bodyPart = BodyPartId.Body },
        new ItemRoute { itemId = "arm_left_01", bodyPart = BodyPartId.ArmLeft },
        new ItemRoute { itemId = "arm_right_01", bodyPart = BodyPartId.ArmRight },
        new ItemRoute { itemId = "leg_left_01", bodyPart = BodyPartId.LegLeft },
        new ItemRoute { itemId = "leg_right_01", bodyPart = BodyPartId.LegRight }
    };
    [Header("Debug")]
    [SerializeField] private string debugItemId = "head_01";

    private readonly Dictionary<string, BodyPartId> routeLookup = new Dictionary<string, BodyPartId>(StringComparer.OrdinalIgnoreCase);

    private void Awake()
    {
        BuildLookup();
        Application.deepLinkActivated += OnDeepLinkActivated;
    }

    private void Start()
    {
        if (!processInitialDeepLink)
        {
            return;
        }

        string url = Application.absoluteURL;
        if (!string.IsNullOrEmpty(url))
        {
            HandleDeepLink(url);
        }
    }

    private void OnDestroy()
    {
        Application.deepLinkActivated -= OnDeepLinkActivated;
    }

    [ContextMenu("Apply Debug Item Route")]
    public void ApplyDebugItemRoute()
    {
        RouteByItemId(debugItemId);
    }

    public void HandleDeepLink(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (!TryExtractItemId(url, out string itemId))
        {
            Debug.LogWarning("DeepLinkFlowRouter: No supported item query parameter found in url: " + url);
            return;
        }

        RouteByItemId(itemId);
    }

    public void RouteByItemId(string itemId)
    {
        if (customizeController == null)
        {
            Debug.LogWarning("DeepLinkFlowRouter: CustomizeController is not assigned.");
            return;
        }

        if (string.IsNullOrWhiteSpace(itemId))
        {
            Debug.LogWarning("DeepLinkFlowRouter: Item id is empty.");
            return;
        }

        if (!routeLookup.TryGetValue(itemId.Trim(), out BodyPartId bodyPart))
        {
            Debug.LogWarning("DeepLinkFlowRouter: Unknown item id: " + itemId);
            return;
        }

        customizeController.SelectBodyPart(bodyPart);
        if (autoOpenCameraAfterRoute)
        {
            customizeController.OnTakePhoto();
        }
    }

    private void OnDeepLinkActivated(string url)
    {
        HandleDeepLink(url);
    }

    private void BuildLookup()
    {
        routeLookup.Clear();

        if (itemRoutes == null)
        {
            return;
        }

        for (int i = 0; i < itemRoutes.Length; i++)
        {
            string key = itemRoutes[i].itemId != null ? itemRoutes[i].itemId.Trim() : string.Empty;
            if (string.IsNullOrEmpty(key))
            {
                continue;
            }

            routeLookup[key] = itemRoutes[i].bodyPart;
        }
    }

    private bool TryExtractItemId(string url, out string itemId)
    {
        itemId = null;
        Dictionary<string, string> query = ParseQuery(url);
        if (query == null || query.Count == 0)
        {
            return false;
        }

        if (queryKeys == null || queryKeys.Length == 0)
        {
            if (query.TryGetValue("item", out itemId) && !string.IsNullOrWhiteSpace(itemId))
            {
                itemId = itemId.Trim();
                return true;
            }

            return false;
        }

        for (int i = 0; i < queryKeys.Length; i++)
        {
            string key = queryKeys[i];
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (!query.TryGetValue(key, out itemId) || string.IsNullOrWhiteSpace(itemId))
            {
                continue;
            }

            itemId = itemId.Trim();
            return true;
        }

        return false;
    }

    private Dictionary<string, string> ParseQuery(string url)
    {
        string queryString = ExtractQueryString(url);
        if (string.IsNullOrEmpty(queryString))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        Dictionary<string, string> query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string[] pairs = queryString.Split('&');
        for (int i = 0; i < pairs.Length; i++)
        {
            string pair = pairs[i];
            if (string.IsNullOrEmpty(pair))
            {
                continue;
            }

            int separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            string key = Uri.UnescapeDataString(pair.Substring(0, separator));
            string value = Uri.UnescapeDataString(pair.Substring(separator + 1));
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            query[key.Trim()] = value;
        }

        return query;
    }

    private string ExtractQueryString(string url)
    {
        int queryIndex = url.IndexOf('?');
        if (queryIndex < 0 || queryIndex >= url.Length - 1)
        {
            return string.Empty;
        }

        int fragmentIndex = url.IndexOf('#', queryIndex);
        int end = fragmentIndex >= 0 ? fragmentIndex : url.Length;
        if (end <= queryIndex + 1)
        {
            return string.Empty;
        }

        return url.Substring(queryIndex + 1, end - queryIndex - 1);
    }
}
