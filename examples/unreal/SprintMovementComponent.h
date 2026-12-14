// Unreal Engine 5.9, C++. Status: untested (no engine was available). Every overridden member was checked against the 5.9 API
// reference except FNetworkPredictionData_Client_Character::AllocateNewMove, whose page was not found: confirm it in the engine header.
// Integration: set this as the character's movement class (ObjectInitializer.SetDefaultSubobjectClass). Call SetWantsToSprint from
// input on the owning client. The wish is replicated inside the saved move, so the server and the client replay it identically.
#pragma once

#include "CoreMinimal.h"
#include "GameFramework/CharacterMovementComponent.h"
#include "SprintMovementComponent.generated.h"

UCLASS()
class USprintMovementComponent : public UCharacterMovementComponent
{
	GENERATED_BODY()

public:
	USprintMovementComponent();

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Sprint") float SprintSpeed = 700.f;   // cm/s

	void SetWantsToSprint(bool bSprint) { bWantsToSprint = bSprint; }

	virtual float GetMaxSpeed() const override;
	virtual void UpdateFromCompressedFlags(uint8 Flags) override;
	virtual class FNetworkPredictionData_Client* GetPredictionData_Client() const override;

	bool bWantsToSprint = false;

	// Saved move: the client's record of one move, replayed after a server correction.
	class FSavedMove_Sprint : public FSavedMove_Character
	{
	public:
		using Super = FSavedMove_Character;
		bool bSavedWantsToSprint = false;
		virtual void Clear() override;
		virtual uint8 GetCompressedFlags() const override;
		virtual bool CanCombineWith(const FSavedMovePtr& NewMove, ACharacter* InCharacter, float MaxDelta) const override;
		virtual void SetMoveFor(ACharacter* C, float InDeltaTime, FVector const& NewAccel, FNetworkPredictionData_Client_Character& ClientData) override;
		virtual void PrepMoveFor(ACharacter* C) override;
	};

	class FNetworkPredictionData_Client_Sprint : public FNetworkPredictionData_Client_Character
	{
	public:
		FNetworkPredictionData_Client_Sprint(const UCharacterMovementComponent& ClientMovement) : FNetworkPredictionData_Client_Character(ClientMovement) {}
		virtual FSavedMovePtr AllocateNewMove() override;
	};
};
