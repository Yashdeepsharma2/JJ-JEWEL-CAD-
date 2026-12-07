#!/usr/bin/env python3
"""Review service source guards only; NOT deployed multi-user authorization/sync or Rhino evidence."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for token in tokens:assert token in s,(path,token)
has('src/Core/JJ.JewelCad.Application/Collaboration/CadReviewService.cs','IUserIdentityService','ICadReviewDocumentAuthority','ReadAuthorizedAsync','s.Version!=expected','s.Commands.Contains(command)','Session owner permission required','Viewer cannot annotate','Overlapping active object proposal','ApprovedForLocalReview','auth.Access.Revision!=p.BaselineRevision','auth.Access.CanOwnReview')
has('tests/JJ.JewelCad.Application.Tests/CadReviewServiceTests.cs','RevocationBlocksRead','RevisionConflictPreventsApproval','DuplicateCommandRefused','ApprovalIsNotGeometryExecution','RevokedDocumentOwnerPrivilegePreventsApproval')
print('PASS: Phase68 bounded authenticated review-service core SOURCE guards; NOT deployed server/RLS/transport/geometry sync acceptance.')
