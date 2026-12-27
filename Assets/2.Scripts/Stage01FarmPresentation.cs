using System;
using JumpJumpJumpJump.Networking;
using UnityEngine;

// 1-1의 화면 표시만 담당합니다. 물리와 점프권은 기존 컴포넌트가 처리합니다.
public sealed class Stage01FarmPresentation : MonoBehaviour
{
    [Serializable]
    private struct ChickFrames
    {
        public Sprite idle;
        public Sprite[] run;
        public Sprite rise;
        public Sprite fall;
        public Sprite failed;
    }

    [Serializable]
    private struct RechargeBadge
    {
        public SpriteRenderer colorSource;
        public SpriteRenderer art;
    }

    [SerializeField] private SharedCharacterNetworkController character;
    [SerializeField] private SpriteRenderer chick;
    [SerializeField] private ChickFrames right;
    [SerializeField] private ChickFrames left;
    [SerializeField] private Sprite[] badgeSprites;
    [SerializeField] private RechargeBadge[] personalBadges;
    [SerializeField] private Camera stageCamera;
    [SerializeField] private SpriteRenderer background;

    private Vector2 previousPosition;
    private Vector2 displayedVelocity;
    private bool facingRight = true;
    private float runTime;
    private float backgroundAspect = -1f;
    private float backgroundHeight = -1f;

    private void OnEnable()
    {
        previousPosition = character.transform.position;
        displayedVelocity = Vector2.zero;
        facingRight = true;
        runTime = 0f;
    }

    private void LateUpdate()
    {
        UpdateChick();
        UpdateBadges();
        FitBackground();
    }

    private void UpdateChick()
    {
        var position = (Vector2)character.transform.position;
        Vector2 displacement = position - previousPosition;
        previousPosition = position;
        float elapsed = Time.deltaTime;

        if (character.Phase != SharedGamePhase.Playing || displacement.sqrMagnitude > 4f)
        {
            displayedVelocity = Vector2.zero;
            runTime = 0f;
        }
        else if (elapsed > 0f)
        {
            // 보간된 화면 위치로 양쪽에서 같은 방식으로 포즈를 고릅니다.
            displayedVelocity = Vector2.Lerp(displayedVelocity, displacement / elapsed, 1f - Mathf.Exp(-22f * elapsed));
            if (Mathf.Abs(displayedVelocity.x) > 0.35f)
                facingRight = displayedVelocity.x > 0f;
        }

        ChickFrames frames = facingRight ? right : left;
        if (character.Phase == SharedGamePhase.Retrying) chick.sprite = frames.failed;
        else if (displayedVelocity.y > 0.55f) chick.sprite = frames.rise;
        else if (displayedVelocity.y < -0.55f) chick.sprite = frames.fall;
        else if (Mathf.Abs(displayedVelocity.x) > 0.35f)
        {
            runTime += elapsed;
            chick.sprite = frames.run[Mathf.FloorToInt(runTime * 10f) % frames.run.Length];
        }
        else
        {
            runTime = 0f;
            chick.sprite = frames.idle;
        }
    }

    private void UpdateBadges()
    {
        foreach (RechargeBadge badge in personalBadges)
        {
            if (!badge.colorSource || !badge.art) continue;

            // 기존 회복 컴포넌트가 인원수에 맞게 정한 색과 표시 상태를 사용합니다.
            Color tint = badge.colorSource.color;
            for (int slot = 0; slot < badgeSprites.Length; slot++)
            {
                if (!tint.Equals(JumpPermissionManager.GetPlayerColor((JumpPlayerColor)slot))) continue;
                badge.art.sprite = badgeSprites[slot];
                break;
            }
            badge.art.color = Color.white;
        }
    }

    private void FitBackground()
    {
        float aspect = stageCamera.aspect;
        float height = stageCamera.orthographicSize * 2f;
        if (backgroundAspect == aspect && backgroundHeight == height) return;
        backgroundAspect = aspect;
        backgroundHeight = height;
        Vector2 spriteSize = background.sprite.bounds.size;
        Vector3 parentScale = background.transform.parent.lossyScale;
        float scale = Mathf.Max(height / spriteSize.y, height * aspect / spriteSize.x);
        background.transform.localScale = new Vector3(scale / parentScale.x, scale / parentScale.y, 1f);
    }
}
