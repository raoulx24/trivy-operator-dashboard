import { ImageUpdateInfoDto } from '@api/models/image-update-info-dto';
import { TagDigestState } from '@api/models/tag-digest-state';

// "a newer version is available" for an image of the image updates (the rule of the "Updates only" toggle of the Image
// Updates page): a newer patch, minor or major tag, or its tag rebuilt upstream (a redeploy picks it up)
export class ImageUpdateUtils {
  static hasUpdate(dto: ImageUpdateInfoDto): boolean {
    return !!dto.newerPatch || !!dto.newerMinor || !!dto.newerMajor || ImageUpdateUtils.isTagMoved(dto);
  }

  // e.g. "Newer patch 1.2.4, minor 1.3.0" or "The tag was rebuilt upstream" (the registry says it has a newer version)
  static describe(dto: ImageUpdateInfoDto): string {
    const newer = [
      dto.newerPatch ? `patch ${dto.newerPatch}` : '',
      dto.newerMinor ? `minor ${dto.newerMinor}` : '',
      dto.newerMajor ? `major ${dto.newerMajor}` : '',
    ].filter(Boolean);

    if (newer.length) {
      return `Newer ${newer.join(', ')}`;
    }

    return ImageUpdateUtils.isTagMoved(dto) ? 'The tag was rebuilt upstream' : '';
  }

  private static isTagMoved(dto: ImageUpdateInfoDto): boolean {
    return Number(dto.tagState) === TagDigestState.$2;
  }
}
