// Unreal Engine 5.9, C++. Status: untested; see the header for what was checked.
// Integration: compiled with the header in the same module. Custom movement modes (wall run, mantle) follow the same
// saved-move pattern: put the mode's input bit in the compressed flags and its state in the movement component, never in the actor.
#include "SprintMovementComponent.h"

USprintMovementComponent::USprintMovementComponent() {}

float USprintMovementComponent::GetMaxSpeed() const
{
	return (bWantsToSprint && IsMovingOnGround() && !IsCrouching()) ? SprintSpeed : Super::GetMaxSpeed();
}

void USprintMovementComponent::UpdateFromCompressedFlags(uint8 Flags)
{
	Super::UpdateFromCompressedFlags(Flags);
	bWantsToSprint = (Flags & FSavedMove_Character::FLAG_Custom_0) != 0;   // the server reads the wish the client sent
}

FNetworkPredictionData_Client* USprintMovementComponent::GetPredictionData_Client() const
{
	if (ClientPredictionData == nullptr)
	{
		USprintMovementComponent* Mutable = const_cast<USprintMovementComponent*>(this);
		Mutable->ClientPredictionData = new FNetworkPredictionData_Client_Sprint(*this);
	}
	return ClientPredictionData;
}

void USprintMovementComponent::FSavedMove_Sprint::Clear()
{
	Super::Clear();
	bSavedWantsToSprint = false;
}

uint8 USprintMovementComponent::FSavedMove_Sprint::GetCompressedFlags() const
{
	uint8 Result = Super::GetCompressedFlags();
	if (bSavedWantsToSprint) Result |= FLAG_Custom_0;
	return Result;
}

bool USprintMovementComponent::FSavedMove_Sprint::CanCombineWith(const FSavedMovePtr& NewMove, ACharacter* InCharacter, float MaxDelta) const
{
	// Moves with different wishes must not be merged, or the replay would apply one wish to both.
	const FSavedMove_Sprint* Other = static_cast<const FSavedMove_Sprint*>(NewMove.Get());
	if (bSavedWantsToSprint != Other->bSavedWantsToSprint) return false;
	return Super::CanCombineWith(NewMove, InCharacter, MaxDelta);
}

void USprintMovementComponent::FSavedMove_Sprint::SetMoveFor(ACharacter* C, float InDeltaTime, FVector const& NewAccel, FNetworkPredictionData_Client_Character& ClientData)
{
	Super::SetMoveFor(C, InDeltaTime, NewAccel, ClientData);
	if (const USprintMovementComponent* Mover = Cast<USprintMovementComponent>(C->GetCharacterMovement())) bSavedWantsToSprint = Mover->bWantsToSprint;
}

void USprintMovementComponent::FSavedMove_Sprint::PrepMoveFor(ACharacter* C)
{
	Super::PrepMoveFor(C);
	if (USprintMovementComponent* Mover = Cast<USprintMovementComponent>(C->GetCharacterMovement())) Mover->bWantsToSprint = bSavedWantsToSprint;
}

FSavedMovePtr USprintMovementComponent::FNetworkPredictionData_Client_Sprint::AllocateNewMove()
{
	return FSavedMovePtr(new FSavedMove_Sprint());
}
