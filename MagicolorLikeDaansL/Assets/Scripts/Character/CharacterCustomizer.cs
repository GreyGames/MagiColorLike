using UnityEngine;

public class CharacterCustomizer : MonoBehaviour
{
    [SerializeField] private BodyPartTarget[] targets;
    [SerializeField] private BodyPartId defaultPart = BodyPartId.Head;

    private BodyPartTarget activeTarget;
    private BodyPartId activePartId;

    public BodyPartId ActivePartId => activePartId;

    private void Awake()
    {
        SetActivePart(defaultPart);
    }

    public bool SetActivePart(BodyPartId id)
    {
        BodyPartTarget found = null;
        if (targets != null)
        {
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] != null && targets[i].Id == id)
                {
                    found = targets[i];
                    break;
                }
            }
        }

        bool foundExactMatch = found != null;

        if (found == null && targets != null && targets.Length > 0)
        {
            found = targets[0];
        }

        activeTarget = found;
        if (activeTarget != null)
        {
            activePartId = activeTarget.Id;
        }
        else
        {
            activePartId = defaultPart;
        }

        return foundExactMatch;
    }

    public void ApplyToActive(Texture2D texture)
    {
        if (activeTarget == null)
        {
            Debug.LogWarning("CharacterCustomizer: No active body part selected.");
            return;
        }

        activeTarget.Apply(texture);
    }

    public void ClearActive()
    {
        if (activeTarget == null)
        {
            Debug.LogWarning("CharacterCustomizer: No active body part selected.");
            return;
        }

        activeTarget.Clear();
    }
}
