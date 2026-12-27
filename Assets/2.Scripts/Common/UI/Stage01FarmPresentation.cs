using System;
using JumpJumpJumpJump.Networking;
using UnityEngine;

// 농장 배경과 회복 배지를 관리하고 이동 상태에 맞는 병아리 이미지를 표시합니다.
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

    private ChickAnimation chickAnimation;
    private float backgroundAspect = -1f;
    private float backgroundHeight = -1f;

    private void OnEnable()
    {
        chickAnimation.Reset(character.transform.position);
    }

    private void LateUpdate()
    {
        UpdateChick();
        UpdateBadges();
        FitBackground();
    }

    private void UpdateChick()
    {
        ChickPose pose = chickAnimation.Sample(character.transform.position, character.Phase);
        ChickFrames frames = chickAnimation.FacingRight ? right : left;
        ChickAnimation.Show(chick, pose, frames.idle, frames.run, chickAnimation.RunFrame(),
            frames.rise, frames.fall, frames.failed);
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
