Feature: DayOverview

Feature test for the AI day overview endpoint.

@day-overview @api
Scenario: Overview of a light day
	Given We have user 'Nora' with claims 'ReadWrite'
	When We are connecting as 'Nora'
	And We create 3 incremental tasks tagged 'Nora'
	When We request the day overview
	Then We wait for the day overview to be ready
	Then The response should be 200 OK
	And The overview should contain the LLM summary
	And The overview should not flag a busy day
	And The response should report 3 open tasks
	And The LLM should have been called 1 time(s)
	And The LLM should have received exactly 3 todo items
	And The LLM should have received the 3 oldest tasks of 'Nora'

@day-overview @api
Scenario: Overview of a busy day uses only the 5 oldest tasks
	Given We have user 'Oscar' with claims 'ReadWrite'
	When We are connecting as 'Oscar'
	And We create 7 incremental tasks tagged 'Oscar'
	When We request the day overview
	Then We wait for the day overview to be ready
	Then The response should be 200 OK
	And The overview should flag a busy day
	And The response should report 7 open tasks
	And The LLM should have been called 1 time(s)
	And The LLM should have received exactly 5 todo items
	And The LLM should have received the 5 oldest tasks of 'Oscar'
	And The LLM should not have received task 'Oscar - 7'

@day-overview @api
Scenario: Day overview is partitioned per user
	Given We have user 'Frank' with claims 'ReadWrite'
	And We have user 'Gina' with claims 'ReadWrite'
	When We are connecting as 'Frank'
	And We create 3 incremental tasks tagged 'Frank'
	When We are connecting as 'Gina'
	And We create 3 incremental tasks tagged 'Gina'
	When We are connecting as 'Frank'
	And We request the day overview
	Then We wait for the day overview to be ready
	Then The response should be 200 OK
	And The response should report 3 open tasks
	And The LLM should have received exactly 3 todo items
	And The LLM should not have received task 'Gina - 1'
	When We are connecting as 'Gina'
	And We request the day overview
	Then We wait for the day overview to be ready
	Then The response should be 200 OK
	And The response should report 3 open tasks
	And The LLM should have received exactly 3 todo items
	And The LLM should not have received task 'Frank - 1'

@day-overview @api
Scenario: A repeated request for an unchanged day is served from the cache
	Given We have user 'Lena' with claims 'ReadWrite'
	When We are connecting as 'Lena'
	And We create 3 incremental tasks tagged 'Lena'
	When We request the day overview
	Then We wait for the day overview to be ready
	Then The response should be 200 OK
	And The LLM should have been called 1 time(s)
	When We request the day overview
	Then The response should be 200 OK
	And The overview should contain the LLM summary
	And The LLM should have been called 1 time(s)

@day-overview @api
Scenario: A change to the open tasks invalidates the cache
	Given We have user 'Milo' with claims 'ReadWrite'
	When We are connecting as 'Milo'
	And We create 3 incremental tasks tagged 'Milo'
	When We request the day overview
	Then We wait for the day overview to be ready
	Then The response should be 200 OK
	And The LLM should have been called 1 time(s)
	When We create 1 incremental tasks tagged 'Milo'
	And We request the day overview
	Then The response should be 202 Accepted
	And We wait for the day overview to be ready
	Then The response should be 200 OK
	And The response should report 4 open tasks
	And The LLM should have been called 2 time(s)

@day-overview @api
Scenario: Concurrent requests for a fresh day generate the overview once
	Given We have user 'Vera' with claims 'ReadWrite'
	When We are connecting as 'Vera'
	And We create 3 incremental tasks tagged 'Vera'
	When We send 2 concurrent day overview requests
	Then All concurrent responses should be 202 Accepted
	And We wait for the day overview to be ready
	Then The response should be 200 OK
	And The LLM should have been called 1 time(s)

@day-overview @api
Scenario: A failed LLM generation is reported as 503
	Given We have user 'Uma' with claims 'ReadWrite'
	When We are connecting as 'Uma'
	And We create 3 incremental tasks tagged 'Uma'
	Given We take down the LLM service
	When We request the day overview
	Then The response should be 202 Accepted
	And We wait for the day overview to fail
	When We request the day overview
	Then The response should be 503 Service Unavailable
	And The response should explain the LLM service is unavailable
	And The LLM should have been called 3 time(s)

@day-overview @api
Scenario: Anonymous access is rejected
	When We are connecting anonymously
	And We request the day overview
	Then The response should be 401 Unauthorized
